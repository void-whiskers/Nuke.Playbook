using Nuke.Common.CI.GitHubActions;

namespace Nuke.Playbook.Internal.Github;

// pure string formatting, no I/O - stays static. Every real Octokit call moved to IGithubClient
// (src/Nuke.Playbook/Cli/IGithubClient.cs).
public static class GithubFunctions
{
    // the run's own logs page - not exposed as a single property on the host object, so built up from the
    // pieces that are (works on GitHub Enterprise Server too, since ServerUrl isn't hardcoded to github.com)
    public static string RunLink(this GitHubActions host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return $"{host.ServerUrl}/{host.Repository}/actions/runs/{host.RunId}/job/{host.JobId}";
    }
}
