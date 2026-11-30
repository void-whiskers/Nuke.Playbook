using Nuke.Common.Git;
using Nuke.Common.IO;

namespace Nuke.Playbook.Cli;

/// <summary>
/// Thin wrapper over the real `git` CLI calls IBase.CoreBoot and BuildFunctions.GetChangeSummary
/// make. Implementations just prepare and invoke the real tool - no branching/decision logic
/// belongs here. Contract-tested against the real `git` and a local bare remote.
///
/// Constructed and registered by IBase.CoreBoot (src/Nuke.Playbook/Internal/CoreBootLogic.cs) -
/// that's where it's first needed, and it's stateless, so nothing stops anything registered after
/// CoreBoot (e.g. CoreService) from taking it as a constructor dependency too.
/// </summary>
public interface IGitClient
{
    /// <summary>Sets local (repo-scoped) git config for commits/tags this build makes.</summary>
    void SetConfig(string key, string value);

    void Fetch(string refSpec);

    /// <summary>Tag names (not full refs) reachable from the given branch's remote tracking ref.</summary>
    IReadOnlyCollection<string> GetTagsMergedInto(string branch);

    /// <summary>Full ref names (e.g. `refs/tags/vnext-1.2.3`) under refs/tags/ matching a glob pattern.</summary>
    IReadOnlyCollection<string> GetTagRefs(string pattern);

    /// <summary>Relative paths of files changed within `range` (a `git diff` revision range).</summary>
    IReadOnlyCollection<string> GetChangedFiles(AbsolutePath repoDir, string range);

    /// <summary>Commit messages (`%B`, one entry per commit) within `range` (a `git log` revision range).</summary>
    IReadOnlyCollection<string> GetCommitMessages(AbsolutePath repoDir, string range);

    /// <summary>Repo metadata (branch/remote/commit) parsed from the .git directory at repoDir.</summary>
    GitRepository GetRepository(AbsolutePath repoDir);

    /// <summary>Whether origin/{branch} exists as a remote-tracking ref in repoDir - used to detect the default branch name (main vs master).</summary>
    bool RemoteBranchExists(AbsolutePath repoDir, string branch);

    /// <summary>Branch names (not full refs) on origin matching a glob pattern, e.g. `release-*` (`git ls-remote --heads`).</summary>
    IReadOnlyCollection<string> GetRemoteBranches(string pattern);

    /// <summary>The message of an annotated tag, or null when the tag doesn't exist or has no message.</summary>
    string? GetTagMessage(string tag);

    /// <summary>Whether `ancestor` is reachable from `descendant` (or the same commit): true or false, and null when git cannot say, as when one of the refs is missing.</summary>
    bool? IsAncestor(string ancestor, string descendant);

    /// <summary>The commit HEAD currently points at.</summary>
    string GetCurrentCommit();

    /// <summary>Commits within `range` (a `git log` revision range), newest first.</summary>
    IReadOnlyCollection<GitCommit> GetCommits(string range);

    /// <summary>Creates (or force-moves) an annotated tag, at HEAD unless `target` is given.</summary>
    void CreateTag(string name, string message, string? target = null);

    /// <summary>Pushes a refspec to origin, e.g. `origin/main:refs/heads/release-1.2.3` or a tag name.</summary>
    void Push(string refSpec, bool force = false);

    /// <summary>The commit a tag on origin points to (the commit an annotated tag points at), or null when origin has no such tag.</summary>
    string? GetRemoteTagTarget(string tag);

    /// <summary>Whether origin has a branch or a tag called `name`.</summary>
    bool RemoteRefExists(string name);

    /// <summary>Makes sure a branch or tag is not on origin (`git push origin --delete`): nothing happens when it is already gone, so a retried step can ask for it again.</summary>
    void DeleteRemoteRef(string name);
}
