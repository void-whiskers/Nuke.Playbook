using Nuke.Playbook.Changes;

namespace Nuke.Playbook.Cli;

/// <summary>
/// Thin wrapper over the real Octokit calls IBase.CoreBoot and CoreService make. Implementations
/// just prepare and invoke the real GitHub API call - no branching/decision logic belongs here. Contract-tested with the Octokit clients substituted.
///
/// Every method takes its own gitHubToken rather than the client being constructed with one fixed
/// token - call sites genuinely use two different tokens (the ambient CI token from GitHubActions.Token
/// for most calls, a separate admin RepoToken for branch-admin operations like SetDefaultBranchAsync/
/// RetargetOpenPullRequestsAsync), so there's no single token a client instance could be built with.
///
/// Constructed and registered by IBase.CoreBoot (src/Nuke.Playbook/Internal/CoreBootLogic.cs) -
/// that's where it's first needed, and it's stateless, so nothing stops anything registered after
/// CoreBoot (e.g. CoreService) from taking it as a constructor dependency too.
/// </summary>
public interface IGithubClient
{
    Task<IReadOnlySet<string>> GetPrReferencedIssuesAsync(string fullRepo, int prNumber, string gitHubToken);

    Task<IReadOnlySet<string>> GetPrLabelsAsync(string fullRepo, int prNumber, string gitHubToken);

    /// <summary>Sequential build number per branch+event (not github.run_number, which is global to the workflow file).</summary>
    Task<string> GetSequentialBuildNumberAsync(string fullRepo, long runId, string branch, string eventName, string gitHubToken);

    /// <summary>Pulls the "## Release Notes" section out of each referenced issue's body; skips missing issues or ones without that section.</summary>
    Task<IReadOnlyList<ReleaseNote>> GetReleaseNotesAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken);

    /// <summary>Creates a GitHub Release against an already-pushed tag.</summary>
    Task CreateReleaseAsync(string fullRepo, string tagName, string title, string body, string gitHubToken);

    /// <summary>The name of the repository's current default branch.</summary>
    Task<string> GetDefaultBranchAsync(string fullRepo, string gitHubToken);

    Task SetDefaultBranchAsync(string fullRepo, string branchName, string gitHubToken);

    /// <summary>Retargets every open PR based on fromBranch onto toBranch (used when fromBranch is about to be deleted).</summary>
    Task RetargetOpenPullRequestsAsync(string fullRepo, string fromBranch, string toBranch, string gitHubToken);

    /// <summary>One comment per PR - updates the existing marked comment in place if found, otherwise creates one.</summary>
    Task UpsertPrCommentAsync(string fullRepo, int prNumber, string body, string gitHubToken);
}
