using Nuke.Playbook.Changes;
using Nuke.Playbook.Context;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Testing;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Internal.Github;

internal static class PrCommentExtensions
{
    private const string ReleaseNotesPlaceholder = "{{ReleaseNotes}}";
    private const string ComponentsPlaceholder = "{{Components}}";
    private const string TestingPlaceholder = "{{Testing}}";
    private const string OctopusReleasesPlaceholder = "{{OctopusReleases}}";
    private const string ImageScansPlaceholder = "{{ImageScans}}";
    private const string BuildNumberPlaceholder = "{{BuildNumber}}";
    private const string OldBranchPlaceholder = "{{OldBranch}}";
    private const string NewBranchPlaceholder = "{{NewBranch}}";
    private const string VersionPlaceholder = "{{Version}}";
    private const string ReleasePlaceholder = "{{Release}}";
    private const string SourcePlaceholder = "{{Source}}";
    private const string BranchPlaceholder = "{{Branch}}";

    /// <summary>
    /// Renders the body of the automated PR comment from the "completed_build.md"/"failed_build.md"
    /// templates embedded next to <typeparamref name="T"/>. Release Notes (📋), Components (📦) and
    /// Octopus Releases (🐙) each render as a collapsible details/summary block that's always open (there's
    /// no pass/fail concept for them); Testing (🧪 - Unit Tests, Integration Tests and Database Verification
    /// stacked as three tables under one wrapper) is only open (✅/⚠️ in the summary) when there's something to
    /// look at across any of the three. Every table carries its own "#### {title}" heading (GitHub doesn't
    /// render markdown headings placed inside &lt;summary&gt; itself). A section with no data at all (e.g. no
    /// integration tests ran, or no Octopus releases were created) renders as nothing rather than an empty
    /// box. Components/Testing/Octopus Releases all also appear on the failure template - a failed build may
    /// still have versioned components or created Octopus releases/deployments before a later step failed,
    /// and test/DB failures are frequently *why* it failed - so all of that is still worth showing. Release
    /// Notes (the per-issue text) is the one exception: the failure template has no placeholder for it, since
    /// a failed build's issue list is unreliable (may not have finished resolving) and not particularly
    /// actionable on a failure comment.
    ///
    /// A successful <see cref="BuildType.VersioningPullRequest"/> gets its own "completed_versioning_pr.md"
    /// template instead of "completed_build.md" - this PR isn't shipping code, it's the point where an
    /// already-tested -rc.x build gets promoted to a real release tag, so the messaging is about what's
    /// about to be released rather than what this build itself did.
    /// </summary>
    public static string ToPrComment<T>(
        this ReleaseNotesSummary notes,
        bool isSucceeding,
        IReadOnlyCollection<ProjectTestSummary> unitTests,
        IReadOnlyCollection<ProjectTestSummary> integrationTests,
        IReadOnlyCollection<DatabaseVerificationSummary> databaseVerifications,
        string buildNumber,
        IReadOnlyCollection<OctopusReleaseSummary>? octopusReleases = null,
        Tone tone = Tone.Regular,
        BuildType buildType = BuildType.PullRequest,
        IReadOnlyCollection<ImageScanSummary>? imageScans = null)
        where T : IEmbeddedResourceMarker
    {
        var template = EmbeddedResources.GetResource<T>(TemplateName(isSucceeding, buildType, tone));

        var testingHasIssues = unitTests.Any(p => p.Failed > 0)
            || integrationTests.Any(p => p.Failed > 0)
            || databaseVerifications.Any(d => d.Outcome != DatabaseVerificationOutcome.Passed);

        // unit tests, integration tests and DB verification are three tables in the same collapsible section,
        // same as Components stacks "Changed Components"/"Unchanged Components"/"Artifacts" under one wrapper
        var testingBody = string.Join("\n\n", new[]
        {
            unitTests.ToMarkdown("Unit Tests"),
            integrationTests.ToMarkdown("Integration Tests"),
            databaseVerifications.ToMarkdown("Database Verification"),
        }.Where(section => !string.IsNullOrWhiteSpace(section)));

        var releases = octopusReleases ?? [];
        var octopusBody = releases.ToMarkdown("Octopus Releases");

        // only there when a scan was made, a tick when nothing was found
        var scans = imageScans ?? [];
        var scansHaveFindings = scans.Any(s => s.Vulnerabilities.Count > 0);

        return template
            .Replace(BuildNumberPlaceholder, buildNumber, StringComparison.Ordinal)
            .Replace(ReleaseNotesPlaceholder, WrapInDetails("Release Notes", "📋", open: true, notes.ToReleaseNotesMarkdown()), StringComparison.Ordinal)
            .Replace(ComponentsPlaceholder, WrapInDetails("Components", "📦", open: true, notes.ToComponentsMarkdown(includeArtifacts: false)), StringComparison.Ordinal)
            .Replace(TestingPlaceholder, WrapInDetails("Testing", StatusEmoji(testingHasIssues), testingHasIssues, testingBody), StringComparison.Ordinal)
            .Replace(ImageScansPlaceholder, WrapInDetails("Image Scanning", StatusEmoji(scansHaveFindings), open: true, scans.ToMarkdown("Image Scanning")), StringComparison.Ordinal)
            .Replace(OctopusReleasesPlaceholder, WrapInDetails("Octopus Releases", "🐙", open: true, octopusBody), StringComparison.Ordinal);
    }

    /// <summary>
    /// The comment a pull request gets when a release was cut without it and the branch it was based on was retired: it replaces the build's comment, and says
    /// the request now points at <paramref name="newBranch"/> and that the branch has to be merged into it before the request can merge.
    /// </summary>
    public static string ToRetargetedComment<T>(string oldBranch, string newBranch, Tone tone)
        where T : IEmbeddedResourceMarker =>
        EmbeddedResources.GetResource<T>($"{tone}.retargeted_pr.md")
            .Replace(OldBranchPlaceholder, oldBranch, StringComparison.Ordinal)
            .Replace(NewBranchPlaceholder, newBranch, StringComparison.Ordinal);

    /// <summary>
    /// The body of the pull request opened when a released hotfix conflicts with the release under development: it says which hotfix, which branches, and that the
    /// conflicts are for the reader to resolve (the pull request cannot merge until they are), how to do it on <paramref name="branch"/>, and that it is then merged with a merge commit, so the hotfix is not merged again later.
    /// </summary>
    public static string ToHotfixMergeComment<T>(string version, string release, string source, string branch, Tone tone)
        where T : IEmbeddedResourceMarker =>
        EmbeddedResources.GetResource<T>($"{tone}.hotfix_merge_pr.md")
            .Replace(VersionPlaceholder, version, StringComparison.Ordinal)
            .Replace(ReleasePlaceholder, release, StringComparison.Ordinal)
            .Replace(SourcePlaceholder, source, StringComparison.Ordinal)
            .Replace(BranchPlaceholder, branch, StringComparison.Ordinal);

    private static string TemplateName(bool isSucceeding, BuildType buildType, Tone tone) =>
        isSucceeding switch
        {
            true when buildType == BuildType.VersioningPullRequest => $"{tone}.completed_versioning_pr.md",
            true => $"{tone}.completed_build.md",
            false => $"{tone}.failed_build.md",
        };

    private static string StatusEmoji(bool hasIssues) => hasIssues ? "⚠️" : "✅";

    // wraps body in a <details><summary> block with the given emoji in the summary - the body already
    // carries its own "#### {title}" heading (from ToReleaseNotesMarkdown/ToComponentsMarkdown/ToMarkdown),
    // so this is a pure wrapper with no markdown content generation of its own. Empty body -> section
    // vanishes entirely rather than showing an empty collapsible box.
    private static string WrapInDetails(string title, string emoji, bool open, string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        return $"<details{(open ? " open" : string.Empty)}>\n<summary>{emoji} {title}</summary>\n\n{body}\n\n</details>";
    }
}
