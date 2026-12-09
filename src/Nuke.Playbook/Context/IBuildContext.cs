using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Component;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Testing;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Context;

// Deliberately not IPluginContext : IBuildContext or vice versa - these are two separate views
// over the same InternalBuildContext instance, not a subtype relationship. IPluginContext exists
// so plugin Register methods can be handed pre-lock-safe data without also exposing everything else on
// IBuildContext (most of which isn't safe to read that early - see IPluginContext.cs). The four overlapping properties are declared on both.
public interface IBuildContext
{
    AbsolutePath TempDir { get; }
    string Title { get; }
    bool StaticVersioning { get; }

    /// <summary>The name of the package the software bills of materials are collected into, when the build definition asked for them (IBuild.WithSbom), otherwise null.</summary>
    string? SbomPackageId { get; }

    /// <summary>Whether the build definition asked for software bills of materials.</summary>
    bool IncludeSbom { get; }
    Tone Tone { get; }

    /// <summary>Meta files (build.toml) that parsed successfully, discovered at boot.</summary>
    IReadOnlyCollection<ParsedMetaFile> ParsedMetaFiles { get; }

    /// <summary>Meta files (build.toml) that failed to parse, discovered at boot.</summary>
    IReadOnlyCollection<FailedMetaFile> FailedMetaFiles { get; }

    /// <summary>Build items created from ParsedMetaFiles, before versioning has been applied. Set by CoreBoot.</summary>
    ImmutableArray<BuildItem> IntermediateItems { get; }

    IArtGallery Gallery { get; }
    GitRepository GitRepository { get; }
    string BaseBranch { get; }

    VersionSet BuildVersion { get; }
    BuildType BuildType { get; }

    IBuildItemsCollection BuildItems { get; }

    PrInfo? PullRequest { get; }

    /// <summary>
    /// Changed directories and referenced issues within the range calculated for this build type -
    /// the PR-scoped range (base...HEAD) for regular PRs/branches, or since-the-last-release-tag for
    /// VersioningPullRequest/Release builds.
    /// </summary>
    ChangeSummary ChangeSummary { get; }

    /// <summary>
    /// Release notes gathered by Core_PrepareReleaseNotes (component versions + per-issue notes). Also mirrored
    /// to a JSON file under <see cref="IPluginContext.TempDir"/> for inspection. Null until that target has run (it only runs
    /// for PR/VersioningPullRequest/Release builds).
    /// </summary>
    ReleaseNotesSummary? ReleaseNotes { get; }

    /// <summary>Per-project unit test results, gathered by DotNet_UnitTest. Empty until that target has run.</summary>
    IReadOnlyCollection<ProjectTestSummary> UnitTestSummaries { get; }

    /// <summary>Per-project integration test results, gathered by DotNet_IntegrationTest. Empty until that target has run.</summary>
    IReadOnlyCollection<ProjectTestSummary> IntegrationTestSummaries { get; }

    /// <summary>Per-database SQL verification results, gathered by Sql_DeploymentVerification. Empty until that target has run.</summary>
    IReadOnlyCollection<DatabaseVerificationSummary> DatabaseVerificationSummaries { get; }

    /// <summary>Per-project Octopus release results, gathered by Octopus_CreateDeployments. Empty until that target has run (or if no releases were created).</summary>
    IReadOnlyCollection<OctopusReleaseSummary> OctopusReleaseSummaries { get; }

    /// <summary>What image scanners found in the images this build made, gathered by the image scan. Empty when nothing was scanned.</summary>
    IReadOnlyCollection<ImageScanSummary> ImageScans { get; }

    /// <summary>
    /// The version the candidate gave the software bills of materials package (see <see cref="SbomPackageId"/>): recorded by the candidate build, and read back by
    /// the versioning pull request and the release, which promote that package. Null when there is none.
    /// </summary>
    string? SbomPackageVersion { get; }

    bool IsBuildType(params BuildType[] buildTypes) => buildTypes.Contains(this.BuildType);

    /// <summary>
    /// Gets the release notes gathered by Core_PrepareReleaseNotes. Returns false when that target hasn't run
    /// yet (e.g. the build failed before versioning completed), so consuming steps can decide how to proceed
    /// rather than throwing.
    /// </summary>
    bool TryGetReleaseNoteInfo([NotNullWhen(true)] out ReleaseNotesSummary? summary)
    {
        summary = this.ReleaseNotes;
        return summary != null;
    }
}
