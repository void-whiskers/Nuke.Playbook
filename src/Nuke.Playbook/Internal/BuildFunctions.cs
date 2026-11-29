using System.Collections.Immutable;
using System.IO.Abstractions;
using System.Text.RegularExpressions;
using Nuke.Common.IO;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Internal;

// pure/git-decision helpers that don't touch build state - the actual git calls go through
// IGitClient (src/Nuke.Playbook/Cli/), registered by IBase.CoreBoot.
internal static class BuildFunctions
{
    public static readonly Regex IssueReferencePattern = new(@"#(?<issue>\d+)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static ChangeSummary GetChangeSummary(IGitClient gitClient, AbsolutePath repoDir, string? compareBranch, BuildType buildType, Version lastReleasedVersion)
    {
        // regular PR/branch builds only care about what's new on this branch (partial graph).
        // versioning PRs and releases need everything since the last release tag (full graph) -
        // if there's no prior release yet, that means the entire history.
        var anchor = buildType is BuildType.Release or BuildType.VersioningPullRequest
            ? lastReleasedVersion == Version.Empty ? null : lastReleasedVersion.ToString()
            : $"origin/{compareBranch}";

        // git diff's triple-dot compares against the merge-base, correctly isolating HEAD's own changes.
        // git log's triple-dot is the symmetric difference instead - it also pulls in commits unique to
        // the anchor side, so it needs the two-dot form to get only "on HEAD, not on anchor".
        var diffRange = anchor == null ? "HEAD" : $"{anchor}...HEAD";
        var logRange = anchor == null ? "HEAD" : $"{anchor}..HEAD";

        var gitChanges = gitClient.GetChangedFiles(repoDir, diffRange).Select(c => repoDir / c)
            .Where(f => f.Exists("file"))
            .Distinct()
            .ToImmutableHashSet();

        var referencedIssues = IssueReferencePattern
            .Matches(string.Join(Environment.NewLine, gitClient.GetCommitMessages(repoDir, logRange)))
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        return new ChangeSummary
        {
            ChangedBuildFiles = gitChanges,
            ReferencedIssues = referencedIssues,
        };
    }

    // walks up from a changed file's directory to the nearest ancestor (inclusive) containing a build.toml -
    // that's the component root, however many levels below it the file that actually changed lives. Returns
    // null once it reaches repoDir without finding one, i.e. the file isn't under any component at all.
    public static AbsolutePath? FindBuildComponentFromFileChange(this AbsolutePath file, IFileSystem fileSystem, AbsolutePath repoDir)
    {
        var current = file.Parent;
        while (current != null)
        {
            if (fileSystem.File.Exists(current / "build.toml"))
                return current / "build.toml";

            if (current == repoDir)
                return null;

            current = current.Parent;
        }

        return null;
    }
}
