using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using System.IO.Compression;
using NuGet.Packaging;
using NuGet.Versioning;
using Nuke.Common.IO;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Sbom;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class SbomPackages : ISbomPackages
{
    private static readonly SbomKind[] _kinds = [SbomKind.DotNet, SbomKind.Docker];

    private readonly IBuildContext _buildContext;
    private readonly IFileSystem _fileSystem;

    public SbomPackages(IBuildContext buildContext, IFileSystem fileSystem)
    {
        this._buildContext = buildContext;
        this._fileSystem = fileSystem;
    }

    public string PackageId => this._buildContext.SbomPackageId ?? throw new InvalidOperationException("The build definition has no software bill of materials package");

    public AbsolutePath? Pack()
    {
        var files = this.Files().ToArray();
        if (files.Length == 0)
        {
            Log.Warning("No software bills of materials were made, so there is no {package} package", this.PackageId);
            return null;
        }

        var version = this._buildContext.BuildVersion.VersionAtBuildTime.ToString();
        var directory = this._buildContext.TempDir / "packages" / "nuget" / "sbom";
        this._fileSystem.Directory.CreateDirectory(directory);
        var package = directory / $"{this.PackageId}.{version}.nupkg";

        var builder = new PackageBuilder
        {
            Id = this.PackageId,
            Version = NuGetVersion.Parse(version),
            Description = $"The software bills of materials (CycloneDX) of {this._buildContext.Title} {version}: of its packages and applications, and of its images.",
        };
        builder.Authors.Add(this._buildContext.Title);
        foreach (var (kind, file) in files)
        {
            var content = new MemoryStream(this._fileSystem.File.ReadAllBytes(file));
            builder.Files.Add(new PhysicalPackageFile(content) { TargetPath = $"sbom/{FolderOf(kind)}/{file.Name}" });
        }

        var output = this._fileSystem.File.Create(package);
        using (output)
        {
            builder.Save(output);
        }

        Log.Information("Packed {count} software bills of materials into {package}", files.Length, package.Name);
        return package;
    }

    // The versions inside the bills of materials are the candidate's: changed to the versions the release gives, for everything this release changed, and for
    // the package itself. The files are also kept outside the package, where the release looks for what to attach.
    public void PromoteContents(AbsolutePath package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var candidate = Version.Parse(this._buildContext.SbomPackageVersion ?? throw new InvalidOperationException("The release candidate did not record the software bill of materials package"));
        var promotions = new Dictionary<string, (Version Rc, Version Release)>(StringComparer.OrdinalIgnoreCase)
        {
            [this.PackageId] = (candidate, candidate.ReleaseVersion()),
        };
        foreach (var item in this._buildContext.BuildItems.OnlyChanged().WithAction<IBuildArtifact>())
        {
            var rc = item.Version.VersionAtBuildTime;
            foreach (var artifact in item.Actions)
            {
                promotions[artifact.NativeName] = (rc, rc.ReleaseVersion());
                promotions[artifact.NativeFullName] = (rc, rc.ReleaseVersion());
                promotions[artifact.FullyQualifiedName] = (rc, rc.ReleaseVersion());
            }
        }

        using var archive = ZipFile.Open(package, ZipArchiveMode.Update);
        foreach (var entry in archive.Entries.Where(e => e.FullName.StartsWith("sbom/", StringComparison.Ordinal) && e.FullName.EndsWith(".cdx.json", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            var promoted = SbomDocument.Promote(text, promotions);
            var name = entry.FullName;
            entry.Delete();
            using (var writer = new StreamWriter(archive.CreateEntry(name).Open()))
            {
                writer.Write(promoted);
            }

            var kind = name.StartsWith($"sbom/{FolderOf(SbomKind.Docker)}/", StringComparison.Ordinal) ? SbomKind.Docker : SbomKind.DotNet;
            var directory = SbomFiles.Directory(this._buildContext.TempDir, kind);
            this._fileSystem.Directory.CreateDirectory(directory);
            this._fileSystem.File.WriteAllText(directory / Path.GetFileName(name), promoted);
        }

        Log.Information("Promoted the software bills of materials in {package}", package.Name);
    }

    private IEnumerable<(SbomKind Kind, AbsolutePath File)> Files() =>
        _kinds
            .Select(kind => (Kind: kind, Directory: SbomFiles.Directory(this._buildContext.TempDir, kind)))
            .Where(d => this._fileSystem.Directory.Exists(d.Directory))
            .SelectMany(d => this._fileSystem.Directory.GetFiles(d.Directory, SbomFiles.Pattern).Order(StringComparer.Ordinal).Select(file => (d.Kind, File: (AbsolutePath)file)));

    private static string FolderOf(SbomKind kind) => kind == SbomKind.Docker ? "docker" : "dotnet";
}
