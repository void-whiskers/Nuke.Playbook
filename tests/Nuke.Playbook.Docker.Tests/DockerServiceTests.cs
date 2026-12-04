using System;
using System.Collections.Generic;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.DockerFile;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Docker.Tests;

// What the docker service decides - which images to build, in what order, which to promote - with the docker command line faked.
public sealed class DockerServiceTests : IDisposable
{
    private readonly FakeDockerCli _cli = new();
    private readonly FakeBuildContext _context = new();
    private readonly FakeSettings _settings = new();

    private readonly MockFileSystem _fileSystem = new();

    private readonly ImageArchives _archives;

    public DockerServiceTests() => this._archives = new ImageArchives(this._context, this._cli, this._fileSystem);

    public void Dispose() => this._archives.Dispose();

    private DockerService Service(IEnumerable<IDockerScanner>? scanners = null, Severity? failOn = null) =>
        new(this._context, this._cli, this._settings, new LocalBaseImageResolver(this._context), this._fileSystem, this._archives, scanners ?? [], new DockerScanSettings(failOn));

    private static DockerArtifactName Name(string name) => new(name, $"{name}", $"registry/org/{name}", "org");

    private static VersionedBuildItem Base(string name, bool changed = true) =>
        new([new BaseImage { DockerFile = (AbsolutePath)$"/repo/{name}/Dockerfile", Tags = [], Labels = [], BuildArgs = [], RepositoryUrl = "url", ArtifactName = Name(name), Name = name }])
        {
            Name = name,
            ItemFolder = (AbsolutePath)$"/repo/{name}",
            Version = Versions(changed),
        };

    private static VersionedBuildItem App(string name, string? localBase = null, bool changed = true, string[]? tags = null) =>
        new([new ApplicationImage { DockerFile = (AbsolutePath)$"/repo/{name}/Dockerfile", Tags = tags ?? [], Labels = [], BuildArgs = [], RepositoryUrl = "url", ArtifactName = Name(name), Name = name, LocalBase = localBase }])
        {
            Name = name,
            ItemFolder = (AbsolutePath)$"/repo/{name}",
            Version = Versions(changed),
        };

    private static VersionSet Versions(bool changed) =>
        new() { Original = new Version(1, 0, 0), Updated = changed ? Version.Parse("1.1.0-rc.1") : null };

    private void Items(params VersionedBuildItem[] items) => this._context.BuildItems = TestCore.Items(items);

    private static string[] Names<T>(IReadOnlyCollection<VersionedBuildItem<T>> images)
        where T : DockerImage =>
        images.Select(i => i.Name).ToArray();


    [Fact]
    public void GenerateSboms_ForAnImageThisBuildChanged_SavesTheLocalImageAndScansIt_WithoutPullingIt()
    {
        this.Items(App("web"));

        this.Service().GenerateSboms();

        this._cli.Calls.Should().Equal("save registry/org/web:1.1.0-rc.1", "sbom registry/org/web 1.1.0-rc.1 -> web.docker.cdx.json");
    }

    [Fact]
    public void GenerateSboms_ForAnImageThisBuildDidNotChange_PullsItAtTheVersionItWasReleasedAt_AndScansThat()
    {
        this.Items(App("web", changed: false), Base("runtime"));

        this.Service().GenerateSboms();

        this._cli.Calls.Should().Equal(
            "pull registry/org/web:1.0.0", "save registry/org/web:1.0.0", "sbom registry/org/web 1.0.0 -> web.docker.cdx.json",
            "save registry/org/runtime:1.1.0-rc.1", "sbom registry/org/runtime 1.1.0-rc.1 -> runtime.docker.cdx.json");
    }


    [Fact]
    public void ScanImages_GivesEveryScannerEveryImageThisBuildChanged_FromOneSavedArchiveEach()
    {
        this.Items(App("web"), Base("runtime"), App("old", changed: false));
        var first = new FakeScanner("one");
        var second = new FakeScanner("two");

        this.Service([first, second]).ScanImages();

        first.Scanned.Should().Equal("registry/org/web:1.1.0-rc.1", "registry/org/runtime:1.1.0-rc.1");
        second.Scanned.Should().Equal(first.Scanned);
        this._cli.Calls.Should().Equal("save registry/org/web:1.1.0-rc.1", "save registry/org/runtime:1.1.0-rc.1");
        first.Archives.Distinct().Should().HaveCount(2).And.OnlyContain(a => a.Name.EndsWith(".tar", StringComparison.Ordinal));
    }

    [Fact]
    public void ScanImages_WithFindingsAndNoThreshold_ReportsThemAndPasses()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("one", new ScanFinding("CVE-1", Severity.Critical, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner]).ScanImages();

        act.Should().NotThrow("a build that adds a scanner is not broken by what is already in its images");
    }

    [Fact]
    public void ScanImages_WithAThreshold_FailsWhenAFindingIsAtLeastThatSerious_NamingTheImageAndTheScanner()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Medium, "zlib", "1.2", null), new ScanFinding("CVE-2", Severity.High, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner], Severity.High).ScanImages();

        act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("High").And.Contain("1 in registry/org/web:1.1.0-rc.1 (grype)").And.Contain("DockerScanFailOn");
    }

    [Fact]
    public void ScanImages_GivesTheBuildWhatWasFound_ForThePullRequestComment_EvenWhenItThenFails()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Critical, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner], Severity.High).ScanImages();

        act.Should().Throw<BuildConfigurationException>();
        var scan = this._context.ImageScans.Should().ContainSingle().Which;
        scan.Image.Should().Be("registry/org/web:1.1.0-rc.1");
        scan.Scanner.Should().Be("grype");
        scan.Vulnerabilities.Should().ContainSingle().Which.Should().Be(new Nuke.Playbook.Scanning.ImageVulnerability("CVE-1", "Critical", "openssl", "3.0", "3.1"));
    }

    [Fact]
    public void ScanImages_OfCleanImages_GivesTheBuildScansWithNothingFound_SoTheCommentCanTickThem()
    {
        this.Items(App("web"));

        this.Service([new FakeScanner("grype")]).ScanImages();

        this._context.ImageScans.Should().ContainSingle().Which.Vulnerabilities.Should().BeEmpty();
    }

    [Fact]
    public void ScanImages_WithAThreshold_PassesWhenEveryFindingIsLessSerious()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Medium, "zlib", "1.2", null), new ScanFinding("CVE-3", Severity.Unknown, "x", "1", null));

        var act = () => this.Service([scanner], Severity.High).ScanImages();

        act.Should().NotThrow();
    }

    [Fact]
    public void Login_LogsInToTheRegistryHost()
    {
        this.Service().Login("user", "token");

        this._cli.Logins.Should().Equal(("user", "token", "ghcr.io"));
    }

    [Fact]
    public void BuildBaseImages_BuildsTheChangedBaseImages()
    {
        this.Items(Base("sdk"), Base("runtime", changed: false));

        this.Service().BuildBaseImages();

        this._cli.BuiltBaseImages.Should().Equal("sdk");
    }

    [Fact]
    public void BuildBaseImages_AddsAnUnchangedBaseImageAChangedApplicationImageBuildsFrom()
    {
        this.Items(Base("sdk", changed: false), App("web", localBase: "sdk"));

        this.Service().BuildBaseImages();

        this._cli.BuiltBaseImages.Should().Equal("sdk");
    }

    [Fact]
    public void BuildBaseImages_ABaseImageThatIsAlreadyDueIsNotAddedTwice()
    {
        this.Items(Base("sdk"), App("web", localBase: "SDK"));

        this.Service().BuildBaseImages();

        this._cli.BuiltBaseImages.Should().Equal("sdk");
    }

    [Fact]
    public void BuildBaseImages_ALocalBaseThatDoesNotExist_FailsTheBuild()
    {
        this.Items(App("web", localBase: "nowhere"), App("api", localBase: "gone"));

        var act = () => this.Service().BuildBaseImages();

        act.Should().Throw<Exception>().WithMessage("Application images listed base images that could not be found: nowhere, gone");
        this._cli.BuiltBaseImages.Should().BeEmpty();
    }

    [Fact]
    public void BuildAppImages_BuildsTheChangedApplicationImagesAgainstTheirLocalBase()
    {
        this.Items(Base("sdk"), App("web", localBase: "sdk"), App("api"), App("old", changed: false));

        this.Service().BuildAppImages();

        this._cli.BuiltAppImages.Should().Equal("web", "api");
        this._cli.ResolvedBases.Should().Equal("registry/org/sdk:1.1.0-rc.1", null);
    }

    [Fact]
    public void PublishImages_PushesEveryChangedImage()
    {
        this.Items(Base("sdk"), App("web"), App("old", changed: false));

        this.Service().PublishImages();

        this._cli.Pushed.Should().Equal("sdk", "web");
    }

    [Fact]
    public void PublishImages_RebuildsTheApplicationImagesAgainstTheirLocalBase()
    {
        this.Items(Base("sdk"), App("web", localBase: "sdk"), App("api"));

        this.Service().PublishImages();

        this._cli.PushedBases.Should().Equal(null, "registry/org/sdk:1.1.0-rc.1", null);
    }

    [Fact]
    public void Promote_GivesTheReleaseCandidateItsReleaseTagsInTheRegistry()
    {
        this.Items(App("web"), Base("sdk", changed: false));

        this.Service().Promote();

        this._cli.Calls.Should().Equal("retag registry/org/web:1.1.0-rc.1 as registry/org/web:1.1.0, registry/org/web:sha-abc, registry/org/web:latest");
    }

    [Fact]
    public void Promote_AddsTheTagsTheMetaFileListsToTheRelease()
    {
        this.Items(App("web", tags: ["stable", "1"]));

        this.Service().Promote();

        this._cli.Calls.Should().Equal("retag registry/org/web:1.1.0-rc.1 as registry/org/web:1.1.0, registry/org/web:stable, registry/org/web:1, registry/org/web:sha-abc, registry/org/web:latest");
    }

    [Fact]
    public void LocalBaseImageResolver_ReturnsNullForNoLocalBase_AndForOneThatIsNotInTheBuild()
    {
        this.Items(Base("sdk"));
        var resolver = new LocalBaseImageResolver(this._context);

        resolver.Resolve(null).Should().BeNull();
        resolver.Resolve("  ").Should().BeNull();
        resolver.Resolve("nowhere").Should().BeNull();
    }

    [Fact]
    public void LocalBaseImageResolver_TagsALocalBaseWithTheVersionOfThisBuild_AndRemembersIt()
    {
        this.Items(Base("sdk"));
        var resolver = new LocalBaseImageResolver(this._context);

        resolver.Resolve("sdk").Should().Be("registry/org/sdk:1.1.0-rc.1");

        // the build items are not looked at again
        this.Items();
        resolver.Resolve("sdk").Should().Be("registry/org/sdk:1.1.0-rc.1");
    }

    [Fact]
    public void DockerFileBuilder_TagsACandidateWithItsVersionAndTheBuildTimeTags_AndAReleaseWithMore()
    {
        var image = new BaseImage
        {
            DockerFile = (AbsolutePath)"/repo/sdk/Dockerfile",
            Tags = ["latest"],
            Labels = ["a=1"],
            BuildArgs = ["X=1"],
            RepositoryUrl = "url",
            ArtifactName = Name("sdk"),
            Name = "sdk",
        };
        var builder = new DockerFileBuilder(image, this._settings);
        IDockerFileBuilder fluent = builder;

        fluent.WithTag("v1").WithTags(["v2"]).WithLabel("b=2").WithLabels(["c=3"]).WithBuildArg("Y=2").WithBuildArgs(["Z=3"]);

        // the tags the meta file lists are only for a release
        builder.GetTags().Should().Equal("registry/org/sdk:v1", "registry/org/sdk:v2", "registry/org/sdk:sha-abc");
        builder.GetPromotionTags().Should().Equal("registry/org/sdk:v1", "registry/org/sdk:v2", "registry/org/sdk:latest", "registry/org/sdk:sha-abc");
        builder.GetLabels().Should().Equal("a=1", "b=2", "c=3");
        builder.GetBuildArgs().Should().Equal("X=1", "Y=2", "Z=3");
    }

    private sealed class FakeSettings : IDockerSettingsProvider
    {
        public DockerSettings Settings { get; } = new()
        {
            PushRegistry = "ghcr.io/org",
            RegistryName = "ghcr.io",
            RepositoryName = "org",
            Org = "org",
            BuildTimeTags = ["sha-abc"],
        };
    }

    private sealed class FakeScanner : IDockerScanner
    {
        private readonly ScanFinding[] _findings;

        public FakeScanner(string name, params ScanFinding[] findings)
        {
            this.Name = name;
            this._findings = findings;
        }

        public string Name { get; }

        public List<string> Scanned { get; } = [];

        public List<AbsolutePath> Archives { get; } = [];

        public ScanResult Scan(ImageToScan image)
        {
            this.Scanned.Add(image.Image);
            this.Archives.Add(image.Archive);
            return new ScanResult(this.Name, image.Image, this._findings);
        }
    }

    private sealed class FakeDockerCli : IDockerCli
    {
        public List<(string User, string Token, string Registry)> Logins { get; } = [];
        public List<string> BuiltBaseImages { get; } = [];
        public List<string> BuiltAppImages { get; } = [];
        public List<string?> ResolvedBases { get; } = [];
        public List<string> Pushed { get; } = [];
        public List<string?> PushedBases { get; } = [];
        public List<string> Calls { get; } = [];

        public void Login(string username, string token, string registryName) => this.Logins.Add((username, token, registryName));

        public void BuildAndLoad<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null)
            where T : DockerImage
        {
            if (typeof(T) == typeof(BaseImage))
            {
                this.BuiltBaseImages.AddRange(Names(images));
                return;
            }

            this.BuiltAppImages.AddRange(Names(images));
            foreach (var action in images.SelectMany(i => i.Actions))
            {
                this.ResolvedBases.Add(resolveLocalBase?.Invoke(action));
            }
        }

        public void BuildAndPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null)
            where T : DockerImage
        {
            this.Pushed.AddRange(Names(images));
            foreach (var action in images.SelectMany(i => i.Actions))
            {
                this.PushedBases.Add(resolveLocalBase?.Invoke(action));
            }
        }

        public void Retag(string sourceImage, IReadOnlyCollection<string> targetImages) => this.Calls.Add($"retag {sourceImage} as {string.Join(", ", targetImages)}");

        public void Pull(string image) => this.Calls.Add($"pull {image}");

        public void Tag(string sourceImage, string targetImage) => this.Calls.Add($"tag {sourceImage} {targetImage}");

        public void Push(string image) => this.Calls.Add($"push {image}");

        public void Save(string image, AbsolutePath archive) => this.Calls.Add($"save {image}");

        public void GenerateSbom(AbsolutePath archive, AbsolutePath outputFile, string name, string version) => this.Calls.Add($"sbom {name} {version} -> {outputFile.Name}");
    }
}
