using System.Collections.Immutable;
using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Testing;
using Nuke.Playbook.Versioning;
using Serilog;

namespace Nuke.Playbook.Internal;

internal class InternalBuildContext : IBuildContext, IBuildContextMutator
{
    private readonly MetaFileResult _metaFiles;
    private readonly IPluginContext _pluginContext;

    private VersionSet? _buildVersion;

    // GitRepository/BaseBranch used to be Lazy<T>, computed on first access via NukeBuild.RootDirectory
    // directly - that bypassed IGitClient entirely (so faking IGitClient for e2e/isolated test runs
    // didn't stop these from hitting the real repo) and read the wrong root besides (NukeBuild's own
    // static, not IBase.PluginContext.RootDirectory).
    // Computed eagerly here instead, through the injected IGitClient: every real build needs both
    // almost immediately (CoreBootLogic.RunAsync reads BaseBranch right after construction), so the
    // laziness wasn't deferring genuinely-optional work, just masking the hidden NukeBuild.RootDirectory
    // dependency.
    public InternalBuildContext(IPluginContext pluginContext, IArtGallery gallery, MetaFileResult metaFiles, IGitClient gitClient)
    {
        this._pluginContext = pluginContext;
        this.Gallery = gallery;
        this._metaFiles = metaFiles;

        this.GitRepository = gitClient.GetRepository(pluginContext.RootDirectory);
        this.BaseBranch = gitClient.RemoteBranchExists(pluginContext.RootDirectory, "main") ? "main" : "master";
    }

    public IReadOnlyCollection<ParsedMetaFile> ParsedMetaFiles => this._metaFiles.ParsedFiles;
    public IReadOnlyCollection<FailedMetaFile> FailedMetaFiles => this._metaFiles.FailedFiles;

    public ImmutableArray<BuildItem> IntermediateItems { get; private set; } = ImmutableArray<BuildItem>.Empty;

    // TempDir/Title/StaticVersioning/Tone are fixed at boot (IBase.PluginContext, constructed
    // before this object exists) - forwarded rather than recomputed so there's exactly one
    // TonePicker.Pick call and one .build_temp clean per build, not a second copy that could
    // diverge from what plugin Register methods already saw via IPluginContext.
    public AbsolutePath TempDir => this._pluginContext.TempDir;
    public string Title => this._pluginContext.Title;
    public bool StaticVersioning => this._pluginContext.StaticVersioning;
    public string? SbomPackageId => this._pluginContext.SbomPackageId;
    public bool IncludeSbom => this._pluginContext.IncludeSbom;
    public Tone Tone => this._pluginContext.Tone;

    public VersionSet BuildVersion => this._buildVersion ?? throw new InvalidOperationException("The build version has not been calculated yet.");
    public BuildType BuildType { get; private set; }
    public PrInfo? PullRequest { get; private set; }

    public IArtGallery Gallery { get; }

    public IBuildItemsCollection BuildItems { get; private set; } = NullBuildItemsCollection.Instance;

    public GitRepository GitRepository { get; }

    public string BaseBranch { get; }

    public ChangeSummary ChangeSummary { get; private set; } = new ChangeSummary
    {
        ChangedBuildFiles = new HashSet<AbsolutePath>(),
        ReferencedIssues = new HashSet<string>(StringComparer.Ordinal),
    };

    public ReleaseNotesSummary? ReleaseNotes { get; private set; }

    public IReadOnlyCollection<ProjectTestSummary> UnitTestSummaries { get; private set; } = [];
    public IReadOnlyCollection<ProjectTestSummary> IntegrationTestSummaries { get; private set; } = [];
    public IReadOnlyCollection<DatabaseVerificationSummary> DatabaseVerificationSummaries { get; private set; } = [];
    public IReadOnlyCollection<OctopusReleaseSummary> OctopusReleaseSummaries { get; private set; } = [];

    public IReadOnlyCollection<ImageScanSummary> ImageScans { get; private set; } = [];
    public string? SbomPackageVersion { get; private set; }

    public void SetBuildVersion(VersionSet version, BuildType buildType)
    {
        Log.Information("Calculated Build Version: {buildVersion} for type {buildType}", version.VersionAtBuildTime.ToString(), buildType);
        this._buildVersion = version;
        this.BuildType = buildType;
    }

    public void SetPrInfo(PrInfo info)
    {
        this.PullRequest = info;
    }

    public void SetChangeSummary(ChangeSummary summary)
    {
        this.ChangeSummary = summary;
    }

    public void SetReleaseNotes(ReleaseNotesSummary summary)
    {
        this.ReleaseNotes = summary;
    }

    public void SetUnitTestSummaries(IReadOnlyCollection<ProjectTestSummary> summaries)
    {
        this.UnitTestSummaries = summaries;
    }

    public void SetIntegrationTestSummaries(IReadOnlyCollection<ProjectTestSummary> summaries)
    {
        this.IntegrationTestSummaries = summaries;
    }

    public void SetDatabaseVerificationSummaries(IReadOnlyCollection<DatabaseVerificationSummary> summaries)
    {
        this.DatabaseVerificationSummaries = summaries;
    }

    public void SetOctopusReleaseSummaries(IReadOnlyCollection<OctopusReleaseSummary> summaries)
    {
        this.OctopusReleaseSummaries = summaries;
    }

    public void SetImageScans(IReadOnlyCollection<ImageScanSummary> scans)
    {
        this.ImageScans = scans;
    }

    public void SetSbomPackageVersion(string? version)
    {
        this.SbomPackageVersion = version;
    }

    public void SetIntermediateBuildItems(ImmutableArray<BuildItem> buildItems)
    {
        this.IntermediateItems = buildItems;
    }

    public void SetBuildItemsCollection(ImmutableArray<VersionedBuildItem> buildItems)
    {
        this.IntermediateItems = ImmutableArray<BuildItem>.Empty;
        this.BuildItems = new BuildItemsCollection(buildItems);
    }
}
