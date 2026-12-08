using System.IO.Abstractions;
using System.IO.Compression;
using System.Xml.Linq;
using Nuke.Common.IO;
using Nuke.Playbook.Exceptions;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Nuget;

/// <inheritdoc />
public sealed class NugetService<TFeed> : INugetService<TFeed>
{
    private readonly IFileSystem _fileSystem;
    private readonly IPackageDownloader<TFeed> _packageDownloader;

    public NugetService(IFileSystem fileSystem, IPackageDownloader<TFeed> packageDownloader)
    {
        this._fileSystem = fileSystem;
        this._packageDownloader = packageDownloader;
    }

    /// <inheritdoc />
    public async Task<AbsolutePath?> PromoteLibrariesAsync(AbsolutePath workingDirectory, params LibraryPromotion[] packages)
    {
        var toPromote = packages.Where(p => p.Versions.HasChanged).ToArray();
        if (toPromote.Length == 0)
        {
            Log.Debug("No libraries to promote");
            return null;
        }

        // package id -> (rc version, release version) for every package being promoted this run, so a
        // <dependency> on another promoted package can be rewritten too, not just each package's own <version>
        var promotionsByPackageId = toPromote.ToDictionary(
            p => p.Artifact.NativeFullName,
            p => (Rc: p.Versions.VersionAtBuildTime, Release: p.Versions.VersionAtBuildTime.ReleaseVersion()),
            StringComparer.OrdinalIgnoreCase);

        var downDir = workingDirectory / "orig";
        var upDir = workingDirectory / "promoted";
        this.EnsureDirectoryExists(workingDirectory);
        this.EnsureDirectoryExists(downDir);
        this.EnsureDirectoryExists(upDir);

        foreach (var promotion in toPromote)
        {
            var packageId = promotion.Artifact.NativeFullName;
            var (rcVersion, releaseVersion) = promotionsByPackageId[packageId];

            Log.Information("Promoting {package} {rcVersion} -> {releaseVersion}", packageId, rcVersion, releaseVersion);

            var rcPath = downDir / $"{packageId}.{rcVersion}.nupkg";
            await this.DownloadAsync(promotion, rcPath).ConfigureAwait(false);

            var promotedPath = upDir / $"{packageId}.{releaseVersion}.nupkg";
            this._fileSystem.File.Move(rcPath, promotedPath, overwrite: true);

            Log.Information("Copied to {promoted}, re-writing NuGet meta data", promotedPath);
            RewriteNuspecVersions(promotedPath, releaseVersion, promotionsByPackageId);

            Log.Information("Promoted {package} {releaseVersion}", packageId, releaseVersion);
        }

        return upDir;
    }

    private void EnsureDirectoryExists(AbsolutePath directory)
    {
        if (!this._fileSystem.Directory.Exists(directory))
        {
            this._fileSystem.Directory.CreateDirectory(directory);
        }
    }

    private async Task DownloadAsync(LibraryPromotion promotion, AbsolutePath path)
    {
        var source = await this._packageDownloader.DownloadAsync(promotion).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var destination = this._fileSystem.File.Create(path);
            await using (destination.ConfigureAwait(false))
            {
                await source.CopyToAsync(destination).ConfigureAwait(false);
            }
        }
    }

    // a .nupkg is just a zip containing a .nuspec - rewrite that in place rather than recompiling/repacking
    // from source. Handles both flat <dependencies><dependency/></dependencies> and modern per-framework
    // <dependencies><group><dependency/></group></dependencies> layouts, since Descendants() doesn't care
    // which shape it's looking at.
    private static void RewriteNuspecVersions(string nupkgPath, Version releaseVersion, IReadOnlyDictionary<string, (Version Rc, Version Release)> promotionsByPackageId)
    {
        using var archive = ZipFile.Open(nupkgPath, ZipArchiveMode.Update);
        var nuspecEntry = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));

        XDocument document;
        using (var stream = nuspecEntry.Open())
        {
            document = XDocument.Load(stream);
        }

        var root = document.Root ?? throw new BuildConfigurationException($"The nuspec in '{nupkgPath}' is empty");
        var ns = root.Name.Namespace;
        var metadata = root.Element(ns + "metadata") ?? throw new BuildConfigurationException($"The nuspec in '{nupkgPath}' has no <metadata>");
        var version = metadata.Element(ns + "version") ?? throw new BuildConfigurationException($"The nuspec in '{nupkgPath}' has no <version>");
        version.Value = releaseVersion.ToString();

        foreach (var dependency in metadata.Descendants(ns + "dependency"))
        {
            var dependencyId = dependency.Attribute("id")?.Value;
            var versionAttribute = dependency.Attribute("version");

            if (dependencyId == null || versionAttribute == null || !promotionsByPackageId.TryGetValue(dependencyId, out var promoted))
            {
                continue;
            }

            // preserve whatever range/bracket syntax is already there - just swap the RC version text for the
            // release version text within it (e.g. "[1.2.0-rc.1, )" -> "[1.2.0, )")
            versionAttribute.Value = versionAttribute.Value.Replace(promoted.Rc.ToString(), promoted.Release.ToString(), StringComparison.Ordinal);
        }

        var nuspecEntryName = nuspecEntry.FullName;
        nuspecEntry.Delete();
        var newEntry = archive.CreateEntry(nuspecEntryName);
        using var writer = newEntry.Open();
        document.Save(writer);
    }
}
