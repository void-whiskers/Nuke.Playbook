using Octokit;

namespace Nuke.Playbook.Cli.Internal;

/// <summary>Makes the Octokit client for a GitHub token; the seam that lets <see cref="GithubClient"/> run against a substituted API.</summary>
internal interface IGitHubApiClientFactory
{
    IGitHubClient Create(string gitHubToken);
}
