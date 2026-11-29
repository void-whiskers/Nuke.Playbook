namespace Nuke.Playbook.Context;

/// <param name="Repository">owner/name.</param>
/// <param name="RunId">The workflow run id.</param>
/// <param name="RefName">The branch or tag being built.</param>
/// <param name="HeadRef">The pull request's source branch, when it is a pull request.</param>
/// <param name="BaseRef">The pull request's target branch, when it is a pull request.</param>
/// <param name="PullRequestNumber">Set only when the run is for a pull request.</param>
/// <param name="Token">The ambient CI token.</param>
/// <param name="RunLink">Link to this workflow run.</param>
public sealed record GitHubCiHost(string Repository, long RunId, string RefName, string? HeadRef, string? BaseRef, int? PullRequestNumber, string Token, string RunLink) : CiHost
{
    public bool IsPullRequest => this.PullRequestNumber.HasValue;
}
