using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.File;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Cli;
using Nuke.Playbook.Paket.Template;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class PaketService : IPaketService
{
    private readonly IBuildContext _buildContext;
    private readonly IPaketCli _cli;
    private readonly IFileRegistry _fileRegistry;
    private readonly IFileSystem _fileSystem;
    private readonly INugetPushCli _nugetPushCli;
    private readonly INugetService<NugetV3Feed> _nugetService;
    private readonly PaketSettings _settings;

    public PaketService(IBuildContext buildContext, IFileRegistry fileRegistry, PaketSettings settings, IPaketCli cli, INugetPushCli nugetPushCli, INugetService<NugetV3Feed> nugetService, IFileSystem fileSystem)
    {
        this._buildContext = buildContext;
        this._fileRegistry = fileRegistry;
        this._settings = settings;
        this._cli = cli;
        this._nugetPushCli = nugetPushCli;
        this._nugetService = nugetService;
        this._fileSystem = fileSystem;
    }

    public void PrepareTemplateFiles()
    {
        // every package this repo builds (paket or dotnet packed) and the version this build gave it, so a
        // template dependency on one of them is ranged from that version rather than whatever the lock file says
        var repoVersions = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in this._buildContext.BuildItems.WithAction<ILibraryArtifact>())
        {
            foreach (var action in item.Actions)
            {
                repoVersions.TryAdd(action.NativeName, item.Version.VersionAtBuildTime);
            }
        }

        foreach (var item in this._buildContext.BuildItems.WithAction<PaketFile>())
        {
            foreach (var action in item.Actions)
            {
                var builder = new PaketTemplateBuilder(item, action, this._fileRegistry, this._fileSystem, repoVersions);

                action.Configuration(action, builder, item.Version);
                builder.Create();
            }
        }
    }

    public void Pack()
    {
        // pass the versions we've previously calculated so paket applies them rather than
        // recomputing its own from the lock file - package id -> version string for every changed
        // PaketPackage, passed to `paket pack --specific-version` so packages that haven't changed
        // keep their existing lock-file version.
        var specificVersions = this._buildContext.BuildItems.WithAction<PaketPackage>()
            .SelectMany(item => item.Actions.Select(action => (Item: item, Action: action)))
            .ToDictionary(p => p.Action.NativeName, p => p.Item.Version.VersionAtBuildTime.ToString(), StringComparer.Ordinal);

        this._cli.Pack(this._settings.PackageDirectory, this._settings.Configuration, specificVersions);
    }

    public void NugetPush(string? nugetFeed, string? nugetToken)
    {
        Log.Debug("Looking for packages in {packagesLocation}/**/*.nupkg", this._settings.PackageDirectory);

        var globbedFiles = this._fileSystem.GlobFiles(this._settings.PackageDirectory, "*.nupkg");
        var nugetPackagesToPublish = SelectPackagesToPush(globbedFiles, this._buildContext.ChangedPaketPackages());

        Log.Debug("Found {numberOfPackages} to publish.", nugetPackagesToPublish.Count);

        if (string.IsNullOrWhiteSpace(nugetFeed))
        {
            if (nugetPackagesToPublish.Count > 0)
            {
                Log.Warning(
                    "No Nuget feed provided, cannot push packages. The build would have pushed the following packages: {packages}",
                    nugetPackagesToPublish);
            }
            else
            {
                Log.Warning("Nothing found to publish at all. ");
            }
        }
        else
        {
            this._nugetPushCli.Push(nugetPackagesToPublish, nugetFeed, nugetToken);
        }
    }

    public async Task PromoteAsync(string? nugetFeed, string? nugetToken)
    {
        var packagesToPromote = this._buildContext.ChangedPaketPackages()
            .SelectMany(i => i.Actions.Select(a => new LibraryPromotion { Versions = i.Version, Artifact = a }))
            .ToArray();

        if (string.IsNullOrWhiteSpace(nugetFeed) || string.IsNullOrWhiteSpace(nugetToken))
        {
            Log.Warning("No Nuget feed/token provided, cannot promote packages. The build would have promoted: {packages}",
                packagesToPromote.Select(p => p.Artifact.NativeFullName));
            return;
        }

        var promotedFolder = await this._nugetService.PromoteLibrariesAsync(
            this._settings.PromotionDirectory,
            packagesToPromote).ConfigureAwait(false);

        if (promotedFolder != null)
        {
            var nugetPackagesToPublish = this._fileSystem.GlobFiles(promotedFolder, "*.nupkg");
            Log.Debug("Found {numberOfPackages} to publish.", nugetPackagesToPublish.Count);

            this._nugetPushCli.Push(nugetPackagesToPublish, nugetFeed, nugetToken);
        }
    }

    // which .nupkg files on disk actually correspond to a changed build item this build
    private static IReadOnlyCollection<AbsolutePath> SelectPackagesToPush<T>(
        IReadOnlyCollection<AbsolutePath> globbedNupkgFiles,
        IReadOnlyCollection<VersionedBuildItem<T>> changedPackages)
        where T : IBuildArtifact =>
        globbedNupkgFiles
            .Join(
                changedPackages.SelectMany(item => item.Actions.Select(action => $"{action.NativeName}.{item.Version.VersionAtBuildTime}")),
                file => file.NameWithoutExtension,
                key => key,
                (file, _) => file, StringComparer.Ordinal)
            .ToArray();
}
