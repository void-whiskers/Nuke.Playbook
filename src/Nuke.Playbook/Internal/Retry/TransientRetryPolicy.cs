using System.Net;
using Nuke.Common.Tooling;
using Octokit;
using Polly;
using Polly.Retry;
using Serilog;

namespace Nuke.Playbook.Internal.Retry;

/// <summary>
/// The first attempt and then, for a failure that <see cref="IsTransient"/>, up to three more after waits of 2, 4 and 8 seconds (a Polly retry). Any other failure, and the last
/// failure of a transient run, is thrown as it is.
/// </summary>
internal sealed class TransientRetryPolicy : IRetryPolicy
{

    // what git says when the network or the host is the problem, as opposed to a rule or a ref: those are never retried
    private static readonly string[] _transientGitMessages =
    [
        "Could not resolve host",
        "unable to access",
        "RPC failed",
        "returned error: 500",
        "returned error: 502",
        "returned error: 503",
        "returned error: 504",
        "Connection reset",
        "Connection timed out",
        "Connection refused",
        "early EOF",
        "remote end hung up",
        "Failed to connect",
        "SSL_connect",
        "Internal Server Error",
        "Service Unavailable",
        "Bad Gateway",
        "Gateway Time-out",
    ];

    private static readonly ResiliencePropertyKey<string> _description = new("description");

    private readonly ResiliencePipeline _pipeline;

    public TransientRetryPolicy(TimeProvider timeProvider)
    {
        this._pipeline = new ResiliencePipelineBuilder
        {
            TimeProvider = timeProvider,
        }.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromSeconds(2),
            BackoffType = DelayBackoffType.Exponential,
            ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient),
            OnRetry = args =>
            {
                Log.Warning("{step} failed and may work again ({reason}); trying again in {seconds}s ({attempt} of 3)",
                    args.Context.Properties.GetValue(_description, "step"), FirstLine(args.Outcome.Exception?.Message ?? string.Empty), args.RetryDelay.TotalSeconds, args.AttemptNumber + 1);
                return default;
            },
        }).Build();
    }

    public Task RunAsync(string description, Func<Task> step) =>
        this.RunAsync<object?>(description, async () =>
        {
            await step().ConfigureAwait(false);
            return null;
        });

    public async Task<T> RunAsync<T>(string description, Func<Task<T>> step)
    {
        ArgumentNullException.ThrowIfNull(step);

        var context = ResilienceContextPool.Shared.Get();
        context.Properties.Set(_description, description);
        try
        {
            return await this._pipeline.ExecuteAsync(async _ => await step().ConfigureAwait(false), context).ConfigureAwait(false);
        }
        finally
        {
            ResilienceContextPool.Shared.Return(context);
        }
    }

    internal static bool IsTransient(Exception exception) =>
        exception switch
        {
            HttpRequestException => true,
            TimeoutException => true,
            TaskCanceledException => true,
            RateLimitExceededException or AbuseException => true,
            ApiException api => (int)api.StatusCode >= 500 || api.StatusCode == HttpStatusCode.TooManyRequests,
            ProcessException process => _transientGitMessages.Any(m => process.Message.Contains(m, StringComparison.OrdinalIgnoreCase)),
            _ => false,
        };

    private static string FirstLine(string message) => message.Split('\n', 2)[0].Trim();
}
