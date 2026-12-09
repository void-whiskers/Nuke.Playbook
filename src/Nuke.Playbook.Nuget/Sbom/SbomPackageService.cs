using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Context;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Versioning;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Nuget.Sbom;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class SbomPackageService : ISbomPackageService
{
    private readonly IBuildContextMutator _buildContext;
    private readonly INugetPushCli _nugetPushCli;
    private readonly INugetService<SbomFeed> _nugetService;
    private readonly ISbomPackages _packages;

    public SbomPackageService(IBuildContextMutator buildContext, INugetPushCli nugetPushCli, INugetService<SbomFeed> nugetService, ISbomPackages packages)
    {
        this._buildContext = buildContext;
        this._nugetPushCli = nugetPushCli;
        this._nugetService = nugetService;
        this._packages = packages;
    }

    public void PackAndPush(string? sbomFeed, string? sbomToken, bool push)
    {
        var package = this._packages.Pack();
        if (package == null)
        {
            return;
        }

        if (!push)
        {
            Log.Information("The software bill of materials package {package} is made but not pushed: this is a local build (--localNugetPush pushes it)", package.Name);
            return;
        }

        if (string.IsNullOrWhiteSpace(sbomFeed))
        {
            Log.Warning("No Sbom Feed provided, cannot push the software bill of materials package {package}", package.Name);
            return;
        }

        this._nugetPushCli.Push([package], sbomFeed, sbomToken);

        // recorded in the candidate's tag only once it is on the feed: with none recorded, the release makes the bills itself
        this._buildContext.SetSbomPackageVersion(this._buildContext.BuildVersion.VersionAtBuildTime.ToString());
    }

    public async Task PromoteAsync(string? sbomFeed, string? sbomToken)
    {
        var id = this._packages.PackageId;
        var candidate = this._buildContext.SbomPackageVersion;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            Log.Warning("The release candidate did not record a {package} package, so there are no software bills of materials to promote", id);
            return;
        }

        if (string.IsNullOrWhiteSpace(sbomFeed) || string.IsNullOrWhiteSpace(sbomToken))
        {
            Log.Warning("No Sbom Feed/token provided, cannot promote the software bill of materials package {package}", id);
            return;
        }

        var rc = Version.Parse(candidate);
        var promotion = new LibraryPromotion
        {
            Artifact = new SbomPackage { Name = id },
            Versions = new VersionSet { Original = Version.Empty, Updated = rc },
        };

        var folder = await this._nugetService.PromoteLibrariesAsync(this._buildContext.TempDir / "promotion" / "nuget" / "sbom", promotion).ConfigureAwait(false);
        if (folder == null)
        {
            return;
        }

        var promoted = folder / $"{id}.{rc.ReleaseVersion()}.nupkg";
        this._packages.PromoteContents(promoted);
        this._nugetPushCli.Push([promoted], sbomFeed, sbomToken);
    }
}
