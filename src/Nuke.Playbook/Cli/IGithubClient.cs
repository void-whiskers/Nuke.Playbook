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

    /// <summary>The labels of any of the issues or pull requests, together. A number that is neither is left out.</summary>
    Task<IReadOnlySet<string>> GetIssueLabelsAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken);

    /// <summary>Sequential build number per branch+event (not github.run_number, which is global to the workflow file).</summary>
    Task<string> GetSequentialBuildNumberAsync(string fullRepo, long runId, string branch, string eventName, string gitHubToken);

    /// <summary>Pulls the "## Release Notes" section out of each referenced issue's body; skips missing issues or ones without that section.</summary>
    Task<IReadOnlyList<ReleaseNote>> GetReleaseNotesAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken);

    /// <summary>
    /// Makes sure there is a GitHub Release for an already-pushed tag, as a draft: nothing is created when the tag has a release already, draft or published, so a
    /// retried release can ask again. A draft does not reserve the tag name as a published release does when the repository's releases are immutable.
    /// </summary>
    Task EnsureDraftReleaseAsync(string fullRepo, string tagName, string title, string body, string gitHubToken);

    /// <summary>
    /// Makes sure the content is an asset of the release of a tag, under that name: nothing happens when an asset of that name and size is there, one of the
    /// same name and another size is replaced. For a release that is still a draft, as a published one cannot always be changed.
    /// </summary>
    Task EnsureReleaseAssetAsync(string fullRepo, string tagName, string assetName, Stream content, string gitHubToken);

    /// <summary>Publishes the draft release of a tag. Nothing happens when it is published already, and it fails when the tag has no release.</summary>
    Task PublishReleaseAsync(string fullRepo, string tagName, string gitHubToken);

    /// <summary>The number of the open pull request from one branch into another, or null when there is none.</summary>
    Task<int?> FindOpenPullRequestAsync(string fullRepo, string headBranch, string baseBranch, string gitHubToken);


    /// <summary>The name of the repository's current default branch.</summary>
    Task<string> GetDefaultBranchAsync(string fullRepo, string gitHubToken);

    Task SetDefaultBranchAsync(string fullRepo, string branchName, string gitHubToken);

    /// <summary>The numbers of the open pull requests whose base is baseBranch.</summary>
    Task<IReadOnlyList<int>> GetOpenPullRequestNumbersAsync(string fullRepo, string baseBranch, string gitHubToken);

    /// <summary>Retargets every open PR based on fromBranch onto toBranch (used when fromBranch is about to be deleted).</summary>
    Task RetargetOpenPullRequestsAsync(string fullRepo, string fromBranch, string toBranch, string gitHubToken);

    /// <summary>Merges fromBranch into intoBranch on GitHub, with a merge commit carrying message. A conflict is an outcome, not an error.</summary>
    Task<MergeOutcome> MergeBranchAsync(string fullRepo, string intoBranch, string fromBranch, string message, string gitHubToken);

    /// <summary>Makes newBranch from the tip of fromBranch. False when newBranch already exists.</summary>
    Task<bool> CreateBranchAsync(string fullRepo, string newBranch, string fromBranch, string gitHubToken);

    /// <summary>Opens a pull request from headBranch into baseBranch and gives its number.</summary>
    Task<int> CreatePullRequestAsync(string fullRepo, string headBranch, string baseBranch, string title, string body, string gitHubToken);

    /// <summary>Approves a pull request as the owner of the token.</summary>
    Task ApprovePullRequestAsync(string fullRepo, int prNumber, string gitHubToken);

    /// <summary>The commit at the head of a pull request, which is where its checks are shown (a build of the pull request is of a merge of it, which is not).</summary>
    Task<string> GetPullRequestHeadCommitAsync(string fullRepo, int prNumber, string gitHubToken);

    /// <summary>Makes a completed check run on a commit, and returns the address of its page. The token needs permission to write checks.</summary>
    Task<string> CreateCheckRunAsync(string fullRepo, string commit, string name, string title, string summary, string text, CheckRunConclusion conclusion, string gitHubToken);

    /// <summary>One comment per PR - updates the existing marked comment in place if found, otherwise creates one.</summary>
    Task UpsertPrCommentAsync(string fullRepo, int prNumber, string body, string gitHubToken);
}
