using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Testing;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// Minimal settable IBuildContext double for service-logic tests. Only fills in what's cheap/commonly needed
/// (BuildItems, TempDir, BuildVersion, BuildType); GitRepository/Gallery throw since nothing
/// so far needs them - extend as the next test needs a member this doesn't cover yet.
/// </summary>
public sealed class FakeBuildContext : IBuildContextMutator
{
    public IReadOnlyCollection<ParsedMetaFile> ParsedMetaFiles { get; set; } = [];
    public IReadOnlyCollection<FailedMetaFile> FailedMetaFiles { get; set; } = [];
    public ImmutableArray<BuildItem> IntermediateItems { get; set; } = ImmutableArray<BuildItem>.Empty;
    public AbsolutePath TempDir { get; set; } = (AbsolutePath)"/tmp/test-build";
    public VersionSet BuildVersion { get; set; } = new() { Original = Version.Empty, Updated = null };
    public BuildType BuildType { get; set; } = BuildType.Branch;
    public Tone Tone { get; set; } = Tone.Regular;
    public IArtGallery Gallery { get; set; } = ArtGallery.Default;
    public string Title { get; set; } = "test";
    public IBuildItemsCollection BuildItems { get; set; } = NullBuildItemsCollection.Instance;
    public GitRepository GitRepository { get; set; } = FakeBuildEnvironment.RepositoryOn("main", (AbsolutePath)"/repo");
    public PrInfo? PullRequest { get; set; }
    public bool StaticVersioning { get; set; }
    public string? SbomPackageId { get; set; }
    public bool IncludeSbom => this.SbomPackageId != null;
    public string? SbomPackageVersion { get; set; }
    public string BaseBranch { get; set; } = "main";
    public ChangeSummary ChangeSummary { get; set; } = new() { ChangedBuildFiles = new HashSet<AbsolutePath>(), ReferencedIssues = new HashSet<string>(StringComparer.Ordinal) };
    public ReleaseNotesSummary? ReleaseNotes { get; set; }
    public IReadOnlyCollection<ProjectTestSummary> UnitTestSummaries { get; set; } = [];
    public IReadOnlyCollection<ProjectTestSummary> IntegrationTestSummaries { get; set; } = [];
    public IReadOnlyCollection<DatabaseVerificationSummary> DatabaseVerificationSummaries { get; set; } = [];
    public IReadOnlyCollection<OctopusReleaseSummary> OctopusReleaseSummaries { get; set; } = [];
    public IReadOnlyCollection<ImageScanSummary> ImageScans { get; set; } = [];

    public void SetBuildVersion(VersionSet version, BuildType buildType)
    {
        this.BuildVersion = version;
        this.BuildType = buildType;
    }

    public void SetPrInfo(PrInfo info) => this.PullRequest = info;
    public void SetChangeSummary(ChangeSummary summary) => this.ChangeSummary = summary;
    public void SetReleaseNotes(ReleaseNotesSummary summary) => this.ReleaseNotes = summary;
    public void SetUnitTestSummaries(IReadOnlyCollection<ProjectTestSummary> summaries) => this.UnitTestSummaries = summaries;
    public void SetIntegrationTestSummaries(IReadOnlyCollection<ProjectTestSummary> summaries) => this.IntegrationTestSummaries = summaries;
    public void SetDatabaseVerificationSummaries(IReadOnlyCollection<DatabaseVerificationSummary> summaries) => this.DatabaseVerificationSummaries = summaries;
    public void SetOctopusReleaseSummaries(IReadOnlyCollection<OctopusReleaseSummary> summaries) => this.OctopusReleaseSummaries = summaries;
    public void SetImageScans(IReadOnlyCollection<ImageScanSummary> scans) => this.ImageScans = scans;

    public void SetSbomPackageVersion(string? version) => this.SbomPackageVersion = version;
    public void SetIntermediateBuildItems(ImmutableArray<BuildItem> buildItems) => this.IntermediateItems = buildItems;
    public void SetBuildItemsCollection(ImmutableArray<VersionedBuildItem> buildItems) => this.BuildItems = new BuildItemsCollection(buildItems);
}
