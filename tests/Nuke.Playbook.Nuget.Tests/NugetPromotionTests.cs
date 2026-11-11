using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Nuget.Tests;

// Promoting a release candidate package to its release: the package is downloaded, its nuspec is rewritten (the package's own
// version, and any dependency on another package promoted in the same run) and it is put where the push finds it. The download
// is a delegate, so the tests hand it a package built from a nuspec fixture.
public sealed class NugetPromotionTests : IDisposable
{
    private static readonly XNamespace _ns = "http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd";
    private readonly List<string> _downloaded = [];

    private readonly TempRepository _repo = new();

    private AbsolutePath WorkingDirectory => this._repo.Root / "promotion";

    public void Dispose() => this._repo.Dispose();

    private static LibraryPromotion Promotion(string id, string? rc) => new()
    {
        Artifact = new DotnetPack { ProjectFile = (AbsolutePath)$"/repo/{id}/{id}.csproj", Name = id },
        Versions = new VersionSet { Original = new Version(1, 1, 0), Updated = rc is null ? null : Version.Parse(rc) },
    };

    // a nupkg is a zip holding a nuspec: build one from a fixture's nuspec
    private NugetService<NugetV3Feed> Service() => new(this._repo.FileSystem, new FuncDownloader(async promotion =>
    {
        var id = promotion.Artifact.NativeFullName;
        this._downloaded.Add(id);

        var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var nuspec = zip.CreateEntry($"{id}.nuspec");
            var writer = new StreamWriter(nuspec.Open(), Encoding.UTF8);
            await using (writer.ConfigureAwait(false))
            {
                await writer.WriteAsync(EmbeddedFixture.Files("Nuget/Nuspec")[$"{id}.nuspec"]).ConfigureAwait(false);
            }

            var stream = zip.CreateEntry($"lib/net8.0/{id}.dll").Open();
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(new byte[] { 1, 2, 3 }).ConfigureAwait(false);
            }
        }

        memory.Position = 0;
        return memory;
    }));

    private XElement PromotedNuspec(string id, string version)
    {
        using var zip = ZipFile.OpenRead(this.WorkingDirectory / "promoted" / $"{id}.{version}.nupkg");
        using var stream = zip.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open();
        return XDocument.Load(stream).Root!.Element(_ns + "metadata")!;
    }

    private static string DependencyVersions(XElement metadata, string id) =>
        string.Join(" | ", metadata.Descendants(_ns + "dependency").Where(d => string.Equals((string?)d.Attribute("id"), id, StringComparison.OrdinalIgnoreCase)).Select(d => (string?)d.Attribute("version")));

    [Fact]
    public async Task APackageThatChanged_IsDownloadedAndRePublishedAtItsReleaseVersion()
    {
        var promoted = await this.Service().PromoteLibrariesAsync(this.WorkingDirectory, Promotion("Shared", "1.2.0-rc.1"));

        promoted.Should().Be(this.WorkingDirectory / "promoted");
        this._downloaded.Should().Equal("Shared");
        this.PromotedNuspec("Shared", "1.2.0").Element(_ns + "version")!.Value.Should().Be("1.2.0");
        System.IO.File.Exists(this.WorkingDirectory / "orig" / "Shared.1.2.0-rc.1.nupkg").Should().BeFalse("the download is moved to its release name, not left beside it");
    }

    [Fact]
    public async Task APackageContent_IsKeptAsItWas()
    {
        await this.Service().PromoteLibrariesAsync(this.WorkingDirectory, Promotion("Shared", "1.2.0-rc.1"));

        using var zip = ZipFile.OpenRead(this.WorkingDirectory / "promoted" / "Shared.1.2.0.nupkg");
        zip.Entries.Select(e => e.FullName).Should().BeEquivalentTo("Shared.nuspec", "lib/net8.0/Shared.dll");
    }

    [Fact]
    public async Task NothingThatChanged_PromotesNothingAndDownloadsNothing()
    {
        var promoted = await this.Service().PromoteLibrariesAsync(this.WorkingDirectory, Promotion("Shared", null));

        promoted.Should().BeNull();
        this._downloaded.Should().BeEmpty();
        Directory.Exists(this.WorkingDirectory).Should().BeFalse();
    }

    [Fact]
    public async Task OnlyThePackagesThatChanged_AreDownloaded()
    {
        await this.Service().PromoteLibrariesAsync(this.WorkingDirectory, Promotion("Shared", "1.2.0-rc.1"), Promotion("Consumer", null));

        this._downloaded.Should().Equal("Shared");
    }

    [Fact]
    public async Task ADependencyOnAPackagePromotedInTheSameRun_FollowsItToTheReleaseVersionKeepingItsRangeSyntax()
    {
        await this.Service().PromoteLibrariesAsync(this.WorkingDirectory,
            Promotion("Shared", "1.2.0-rc.1"), Promotion("Consumer", "1.2.0-rc.1"));

        var consumer = this.PromotedNuspec("Consumer", "1.2.0");
        DependencyVersions(consumer, "Shared").Should().Be("[1.2.0, )");
        DependencyVersions(consumer, "Newtonsoft.Json").Should().Be("13.0.3", "a dependency that is not being promoted is left alone");
    }

    [Fact]
    public async Task ADependencyOnAPackageNotPromotedInThisRun_IsLeftAsItIs()
    {
        await this.Service().PromoteLibrariesAsync(this.WorkingDirectory, Promotion("Consumer", "1.2.0-rc.1"));

        DependencyVersions(this.PromotedNuspec("Consumer", "1.2.0"), "Shared").Should().Be("[1.2.0-rc.1, )");
    }

    [Fact]
    public async Task DependenciesInFrameworkGroups_AreRewrittenInEveryGroupMatchingIdsIgnoringCase()
    {
        await this.Service().PromoteLibrariesAsync(this.WorkingDirectory,
            Promotion("Shared", "1.2.0-rc.1"), Promotion("GroupedConsumer", "1.2.0-rc.1"));

        var consumer = this.PromotedNuspec("GroupedConsumer", "1.2.0");
        DependencyVersions(consumer, "Shared").Should().Be("1.2.0 | [1.2.0]");
        DependencyVersions(consumer, "Serilog").Should().Be("3.0.0");
    }

    [Fact]
    public async Task ThePromotedPackages_AreAllInOneFolderReadyToPush()
    {
        var promoted = await this.Service().PromoteLibrariesAsync(this.WorkingDirectory,
            Promotion("Shared", "1.2.0-rc.1"), Promotion("Consumer", "1.2.0-rc.1"));

        Directory.GetFiles(promoted!, "*.nupkg").Select(Path.GetFileName).Should().BeEquivalentTo("Shared.1.2.0.nupkg", "Consumer.1.2.0.nupkg");
    }

    private sealed class FuncDownloader : IPackageDownloader<NugetV3Feed>
    {
        private readonly Func<LibraryPromotion, Task<Stream>> _download;

        public FuncDownloader(Func<LibraryPromotion, Task<Stream>> download)
        {
            this._download = download;
        }

        public Task<Stream> DownloadAsync(LibraryPromotion promotion) => this._download(promotion);
    }
}
