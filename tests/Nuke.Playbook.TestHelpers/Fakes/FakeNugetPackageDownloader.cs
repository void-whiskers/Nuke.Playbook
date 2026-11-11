using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Nuke.Playbook.Nuget;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// Serves a minimal .nupkg (a zip holding a nuspec) for whatever package is asked for, rather than going to a feed, and records
/// what was asked for. <see cref="Nupkg"/> is public so fakes for other feeds can serve the same package.
/// </summary>
public sealed class FakeNugetPackageDownloader : IPackageDownloader<NugetV3Feed>
{
    private readonly List<string> _downloaded = [];
    public IReadOnlyCollection<string> Downloaded => this._downloaded;

    /// <summary>Package ids whose download fails, after being recorded as asked for - as a feed that has lost a package does.</summary>
    public ISet<string> Failing { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public Task<Stream> DownloadAsync(LibraryPromotion promotion)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        var id = promotion.Artifact.NativeFullName;
        this._downloaded.Add($"{id}.{promotion.Versions.VersionAtBuildTime}");
        FakeLog.Did("nuget feed", $"download {id} {promotion.Versions.VersionAtBuildTime}");
        if (this.Failing.Contains(id))
        {
            throw new InvalidOperationException($"The feed has no package '{id}' at {promotion.Versions.VersionAtBuildTime}");
        }

        return Task.FromResult(Nupkg(id, promotion.Versions.VersionAtBuildTime.ToString()));
    }

    /// <summary>A package of that id and version: just the nuspec the promotion rewrites.</summary>
    public static Stream Nupkg(string id, string version)
    {
        var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry($"{id}.nuspec");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write($"""
                <?xml version="1.0" encoding="utf-8"?>
                <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
                  <metadata>
                    <id>{id}</id>
                    <version>{version}</version>
                  </metadata>
                </package>
                """);
        }

        memory.Position = 0;
        return memory;
    }
}
