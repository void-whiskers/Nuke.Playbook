using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Cli;
using Nuke.Playbook.Paket.Internal;
using Nuke.Playbook.Paket.Template;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Tests;

// What PaketService does with the build's paket files and packages: writes their templates, packs, and pushes or promotes the
// packages that changed - with the paket and nuget command lines faked and the files real (a temporary directory).
public sealed class PaketServiceTests : IDisposable
{
    private readonly FakeBuildContext _context = new();
    private readonly FakeNugetPackageDownloader _downloader = new();
    private readonly FakePaketCli _paket = new();
    private readonly FakeNugetPushCli _push = new();
    private readonly IFileRegistry _registry;
    private readonly TempRepository _repo = new();

    public PaketServiceTests()
    {
        this._registry = TestCore.FileRegistry(this._repo.FileSystem, keepFilesOnDisk: true);
    }

    private AbsolutePath Packages => this._repo.Root / "packages";

    public void Dispose()
    {
        this._registry.Dispose();
        this._repo.Dispose();
    }

    private PaketService Service() => new(
        this._context,
        this._registry,
        new PaketSettings { Configuration = "Release", PackageDirectory = this.Packages, PromotionDirectory = this._repo.Root / "promotion" },
        this._paket,
        this._push,
        new NugetService<NugetV3Feed>(this._repo.FileSystem, this._downloader),
        this._repo.FileSystem);

    // a paket file and the package it makes, as the paket component makes them
    private VersionedBuildItem Tools(string? updated = null, PaketFile? file = null, string name = "Tools") =>
        new([file ?? new PaketFile { Description = "Tools", Author = "Will", Files = ["bin/*.dll ==> lib"] }, new PaketPackage { Name = name }])
        {
            Name = name,
            ItemFolder = this._repo.Root / "src" / name,
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = updated is null ? null : Version.Parse(updated) },
        };

    private void Items(params VersionedBuildItem[] items) => this._context.BuildItems = TestCore.Items(items);

    private string Template(string path = "src/Tools/paket.template") => this._repo.Read(path).ReplaceLineEndings("\n");

    // ---- the templates ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void PrepareTemplateFiles_WritesAFileTemplateWithTheVersionOfTheBuild()
    {
        this.Items(this.Tools("1.1.0", new PaketFile
        {
            Description = "Tools",
            Author = "Will",
            Files = ["bin/*.dll ==> lib"],
            Options = ["include-referenced-projects"],
        }));

        this.Service().PrepareTemplateFiles();

        this.Template().Should().Be("type file\nid Tools\nversion 1.1.0\nauthors Will\ndescription\n  Tools\ninclude-referenced-projects\nfiles\n  bin/*.dll ==> lib");
    }

    [Fact]
    public void PrepareTemplateFiles_ARepositoryPackageDependency_IsRangedFromTheVersionThisBuildGaveIt_AndOthersAreLocked()
    {
        var shared = new VersionedBuildItem([new PaketPackage { Name = "Shared" }])
        {
            Name = "Shared",
            ItemFolder = this._repo.Root / "src" / "Shared",
            Version = new VersionSet { Original = new Version(2, 0, 0), Updated = Version.Parse("2.1.0") },
        };
        this.Items(shared, this.Tools("1.1.0", new PaketFile { Description = "Tools", Author = "Will", Dependencies = ["Shared", "Newtonsoft.Json"] }));

        this.Service().PrepareTemplateFiles();

        this.Template().Should().EndWith("dependencies\n  Shared >= 2.1.0 < 3.0.0\n  Newtonsoft.Json LOCKEDVERSION");
    }

    [Fact]
    public void PrepareTemplateFiles_AConfigurationThatAddsToTheTemplate_IsAppliedToIt()
    {
        this.Items(this.Tools("1.1.0", new PaketFile
        {
            Description = "Tools",
            Author = "Will",
            Files = ["bin/*.dll ==> lib"],
            Configuration = (_, builder, version) => builder
                .WithSubPath("pack")
                .WithName("Tools.Renamed")
                .WithAuthor("Someone")
                .WithDesciption("Renamed tools")
                .WithVersion(version.VersionAtBuildTime)
                .WithFiles("extra/*.txt ==> content")
                .WithDeps("Serilog")
                .WithOptions("no-default-excludes"),
        }));

        this.Service().PrepareTemplateFiles();

        this.Template("src/Tools/pack/paket.template").Should().Be(
            "type file\nid Tools.Renamed\nversion 1.1.0\nauthors Someone\ndescription\n  Renamed tools\nno-default-excludes\n" +
            "files\n  extra/*.txt ==> content\n  bin/*.dll ==> lib\ndependencies\n  Serilog LOCKEDVERSION");
        this._repo.FileSystem.File.Exists(this._repo.Root / "src" / "Tools" / "paket.template").Should().BeFalse();
    }

    [Fact]
    public void PrepareTemplateFiles_ATemplateAlreadyThere_IsReplaced()
    {
        this._repo.With("src/Tools/paket.template", "an old template");
        this.Items(this.Tools("1.1.0"));

        this.Service().PrepareTemplateFiles();

        this.Template().Should().StartWith("type file\nid Tools");
    }

    [Theory]
    [InlineData("name")]
    [InlineData("author")]
    [InlineData("description")]
    [InlineData("version")]
    public void PrepareTemplateFiles_AProjectTemplate_CannotHaveItsIdentitySet(string setting)
    {
        this.Items(this.Tools("1.1.0", new PaketFile
        {
            TemplateType = TemplateType.Project,
            Configuration = (_, builder, version) => setting switch
            {
                "name" => builder.WithName("Other"),
                "author" => builder.WithAuthor("Other"),
                "description" => builder.WithDesciption("Other"),
                _ => builder.WithVersion(version.VersionAtBuildTime),
            },
        }));

        var act = () => this.Service().PrepareTemplateFiles();

        act.Should().Throw<InvalidOperationException>().WithMessage("Cannot set*for project template.");
    }

    [Fact]
    public void PrepareTemplateFiles_AProjectTemplate_HasTheItemsNameButNoVersion()
    {
        this.Items(this.Tools("1.1.0", new PaketFile { TemplateType = TemplateType.Project, Configuration = (_, builder, _) => builder }));

        this.Service().PrepareTemplateFiles();

        this.Template().Should().Be("type project\nid Tools");
    }

    // ---- pack, push and promote ------------------------------------------------------------------------------------------------

    [Fact]
    public void Pack_PassesTheVersionOfEachPackage()
    {
        this.Items(this.Tools("1.1.0"), this.Tools(null, name: "Other"));

        this.Service().Pack();

        var (directory, configuration, versions) = this._paket.Packs.Should().ContainSingle().Which;
        directory.Should().Be(this.Packages);
        configuration.Should().Be("Release");
        versions.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tools"] = "1.1.0", ["Other"] = "1.0.0" });
    }

    private void Nupkgs(params string[] names)
    {
        foreach (var name in names)
        {
            this._repo.With($"packages/{name}.nupkg");
        }
    }

    [Fact]
    public void NugetPush_PushesThePackagesThatChanged_AndNotTheRest()
    {
        this.Nupkgs("Tools.1.1.0", "Tools.1.0.0", "Other.1.0.0");
        this.Items(this.Tools("1.1.0"), this.Tools(null, name: "Other"));

        this.Service().NugetPush("https://feed.example", "token");

        var (packages, feed, token) = this._push.Pushes.Should().ContainSingle().Which;
        packages.Select(p => p.Name).Should().Equal("Tools.1.1.0.nupkg");
        (feed, token).Should().Be(("https://feed.example", "token"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NugetPush_WithoutAFeed_PushesNothing(bool somethingToPush)
    {
        this.Nupkgs(somethingToPush ? ["Tools.1.1.0"] : []);
        this.Items(this.Tools("1.1.0"));

        this.Service().NugetPush(null, "token");

        this._push.Pushes.Should().BeEmpty();
    }

    [Fact]
    public async Task Promote_DownloadsEachChangedPackageAndPushesItAtTheReleaseVersion()
    {
        this.Items(this.Tools("1.1.0-rc.1"), this.Tools(null, name: "Other"));

        await this.Service().PromoteAsync("https://feed.example", "token");

        this._downloader.Downloaded.Should().Equal("Tools.1.1.0-rc.1");
        var (packages, feed, token) = this._push.Pushes.Should().ContainSingle().Which;
        packages.Select(p => p.Name).Should().Equal("Tools.1.1.0.nupkg");
        (feed, token).Should().Be(("https://feed.example", "token"));
    }

    [Theory]
    [InlineData(null, "token")]
    [InlineData("https://feed.example", null)]
    [InlineData(" ", "token")]
    public async Task Promote_WithoutAFeedOrToken_DoesNothing(string? feed, string? token)
    {
        this.Items(this.Tools("1.1.0-rc.1"));

        await this.Service().PromoteAsync(feed, token);

        this._downloader.Downloaded.Should().BeEmpty();
        this._push.Pushes.Should().BeEmpty();
    }

    [Fact]
    public async Task Promote_WhenNothingChanged_PushesNothing()
    {
        this.Items(this.Tools(null));

        await this.Service().PromoteAsync("https://feed.example", "token");

        this._push.Pushes.Should().BeEmpty();
    }

    private sealed class FakePaketCli : IPaketCli
    {
        public List<(AbsolutePath PackageDirectory, string? Configuration, IReadOnlyDictionary<string, string> SpecificVersions)> Packs { get; } = [];

        public void Pack(AbsolutePath packageDirectory, string? configuration, IReadOnlyDictionary<string, string> specificVersions) =>
            this.Packs.Add((packageDirectory, configuration, specificVersions));
    }
}
