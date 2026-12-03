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
public sealed class FakeNugetPackageDownloader : IPackageDownloader<NugetV3Feed>, IPackageDownloader<SbomFeed>
{
    private readonly List<string> _downloaded = [];
    public IReadOnlyCollection<string> Downloaded => this._downloaded;

    /// <summary>Whether the packages served carry a software bill of materials in their sbom folder, made at the version asked for, as a release candidate built with one does.</summary>
    public bool WithSbom { get; set; }

    /// <summary>When set, a package it has been pushed is served as it was pushed, as a feed does.</summary>
    public FakeNugetPushCli? Feed { get; set; }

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

        var fileName = $"{id}.{promotion.Versions.VersionAtBuildTime}.nupkg";
        return Task.FromResult<Stream>(this.Feed != null && this.Feed.Pushed.TryGetValue(fileName, out var pushed)
            ? new MemoryStream(pushed)
            : Nupkg(id, promotion.Versions.VersionAtBuildTime.ToString(), this.WithSbom));
    }

    /// <summary>A package of that id and version: just the nuspec the promotion rewrites.</summary>
    public static Stream Nupkg(string id, string version, bool withSbom = false)
    {
        var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry($"{id}.nuspec");
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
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

            if (withSbom)
            {
                var sbom = archive.CreateEntry($"sbom/{id}.cdx.json");
                using var sbomWriter = new StreamWriter(sbom.Open(), new UTF8Encoding(false));
                sbomWriter.Write(System.Text.Json.JsonSerializer.Serialize(new
                {
                    bomFormat = "CycloneDX",
                    metadata = new { component = new { type = "library", name = id, version, purl = $"pkg:nuget/{id}@{version}" } },
                    dependencies = new[] { new { @ref = $"pkg:nuget/{id}@{version}", dependsOn = Array.Empty<string>() } },
                }));
            }
        }

        memory.Position = 0;
        return memory;
    }
}
