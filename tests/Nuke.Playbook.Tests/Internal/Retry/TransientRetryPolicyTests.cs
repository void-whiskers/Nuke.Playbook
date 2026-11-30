using System.Net;
using AwesomeAssertions;
using NSubstitute;
using Nuke.Common.Tooling;
using Nuke.Playbook.Internal.Retry;
using Octokit;

namespace Nuke.Playbook.Tests.Internal.Retry;

// A step that fails because GitHub or the network is briefly unavailable is run again; a step that fails for any other reason is not.
public class TransientRetryPolicyTests
{
    private readonly List<TimeSpan> _waits = [];

    private TransientRetryPolicy Policy() => new(new ImmediateTimeProvider(this._waits));

    // waits are recorded and over at once, so the tests do not sleep
    private sealed class ImmediateTimeProvider : TimeProvider
    {
        private readonly List<TimeSpan> _waits;

        public ImmediateTimeProvider(List<TimeSpan> waits)
        {
            this._waits = waits;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            this._waits.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    [Fact]
    public async Task AStepThatWorks_RunsOnceAndWaitsForNothing()
    {
        var runs = 0;

        await this.Policy().RunAsync("step", () =>
        {
            runs++;
            return Task.CompletedTask;
        });

        runs.Should().Be(1);
        this._waits.Should().BeEmpty();
    }

    [Fact]
    public async Task AStepThatFailsTransientlyThenWorks_IsRunAgainAfterTwoSeconds_AndGivesItsResult()
    {
        var runs = 0;

        var result = await this.Policy().RunAsync("step", () => ++runs == 1 ? throw new HttpRequestException("503") : Task.FromResult("done"));

        result.Should().Be("done");
        runs.Should().Be(2);
        this._waits.Should().Equal(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task AStepThatKeepsFailingTransiently_IsRunFourTimesWithTwoFourAndEightSecondWaits_ThenThrowsTheLastFailure()
    {
        var runs = 0;

        var act = () => this.Policy().RunAsync("step", () =>
        {
            runs++;
            throw new HttpRequestException($"failure {runs}");
        });

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Be("failure 4");
        runs.Should().Be(4);
        this._waits.Should().Equal(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task AStepThatFailsForAnyOtherReason_IsNotRunAgain()
    {
        var runs = 0;

        var act = () => this.Policy().RunAsync("step", () =>
        {
            runs++;
            throw new InvalidOperationException("a rule says no");
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
        runs.Should().Be(1);
        this._waits.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.GatewayTimeout, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.UnprocessableEntity, false)]
    [InlineData(HttpStatusCode.Conflict, false)]
    public void AnApiFailure_IsTransientWhenGitHubIsFailingOrBusyAndNotWhenTheRequestIsWrong(HttpStatusCode status, bool expected)
    {
        TransientRetryPolicy.IsTransient(new ApiException("failed", status)).Should().Be(expected);
    }

    [Theory]
    [InlineData("fatal: unable to access 'https://github.com/o/r/': Could not resolve host: github.com", true)]
    [InlineData("error: RPC failed; HTTP 502 curl 22 The requested URL returned error: 502", true)]
    [InlineData("fatal: the remote end hung up unexpectedly", true)]
    [InlineData("remote: error: GH013: Repository rule violations found for refs/tags/1.0.0", false)]
    [InlineData("! [rejected] main -> main (non-fast-forward)", false)]
    [InlineData("fatal: Authentication failed for 'https://github.com/o/r/'", false)]
    public void AGitFailure_IsTransientWhenTheNetworkIsTheProblemAndNotWhenARuleOrARefIs(string output, bool expected)
    {
        TransientRetryPolicy.IsTransient(GitFailing(output)).Should().Be(expected);
    }

    private static ProcessException GitFailing(string errorOutput)
    {
        var process = Substitute.For<IProcess>();
        process.FileName.Returns("git");
        process.ExitCode.Returns(1);
        process.Output.Returns([new Output { Type = OutputType.Err, Text = errorOutput }]);
        return new ProcessException(process);
    }
}
