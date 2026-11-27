using System.Collections.Concurrent;
using Octokit;

namespace Nuke.Playbook.Cli.Internal;

/// <summary>The real Octokit client, made once per token and reused.</summary>
internal sealed class GitHubApiClientFactory : IGitHubApiClientFactory
{
    private readonly ConcurrentDictionary<string, IGitHubClient> _clients = new(StringComparer.Ordinal);

    public IGitHubClient Create(string gitHubToken)
    {
        ArgumentNullException.ThrowIfNull(gitHubToken);
        return this._clients.GetOrAdd(gitHubToken, token => new GitHubClient(new ProductHeaderValue("Nuke.Playbook")) { Credentials = new Credentials(token) });
    }
}
