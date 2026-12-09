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
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.Scanning;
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

    private DockerService Service(IEnumerable<IDockerScanner>? scanners = null, Severity? failOn = null, IImageArchives? archives = null) =>
        new(this._context, this._cli, this._settings, new LocalBaseImageResolver(this._context), this._fileSystem, archives ?? this._archives, new StaticScanners((scanners ?? []).ToArray()), new DockerScanSettings(failOn));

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
    public void CheckImages_Sbom_ForAnImageThisBuildChanged_SavesTheLocalImageAndScansIt_WithoutPullingIt()
    {
        this.Items(App("web"));

        this.Service().CheckImages(makeSboms: true, scan: false);

        this._cli.Calls.Should().Equal("save registry/org/web:1.1.0-rc.1", "sbom registry/org/web 1.1.0-rc.1 -> web.docker.cdx.json");
    }

    [Fact]
    public void CheckImages_Sbom_ForAnImageThisBuildDidNotChange_PullsItAtTheVersionItWasReleasedAt_AndScansThat()
    {
        this.Items(App("web", changed: false), Base("runtime"));

        this.Service().CheckImages(makeSboms: true, scan: false);

        this._cli.Calls.Should().Equal(
            "pull registry/org/web:1.0.0", "save registry/org/web:1.0.0", "sbom registry/org/web 1.0.0 -> web.docker.cdx.json",
            "save registry/org/runtime:1.1.0-rc.1", "sbom registry/org/runtime 1.1.0-rc.1 -> runtime.docker.cdx.json");
    }


    [Fact]
    public void CheckImages_Scanning_GivesEveryScannerEveryImageThisBuildChanged_FromOneSavedArchiveEach()
    {
        this.Items(App("web"), Base("runtime"), App("old", changed: false));
        var first = new FakeScanner("one");
        var second = new FakeScanner("two");

        this.Service([first, second]).CheckImages(makeSboms: false, scan: true);

        first.Scanned.Should().Equal("registry/org/web:1.1.0-rc.1", "registry/org/runtime:1.1.0-rc.1");
        second.Scanned.Should().Equal(first.Scanned);
        this._cli.Calls.Should().Equal("save registry/org/web:1.1.0-rc.1", "save registry/org/runtime:1.1.0-rc.1");
        first.Archives.Distinct().Should().HaveCount(2).And.OnlyContain(a => a.Name.EndsWith(".tar", StringComparison.Ordinal));
    }

    [Fact]
    public void CheckImages_Scanning_WithFindingsAndNoThreshold_ReportsThemAndPasses()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("one", new ScanFinding("CVE-1", Severity.Critical, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner]).CheckImages(makeSboms: false, scan: true);

        act.Should().NotThrow("a build that adds a scanner is not broken by what is already in its images");
    }

    [Fact]
    public void CheckImages_Scanning_WithAThreshold_FailsWhenAFindingIsAtLeastThatSerious_NamingTheImageAndTheScanner()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Medium, "zlib", "1.2", null), new ScanFinding("CVE-2", Severity.High, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner], Severity.High).CheckImages(makeSboms: false, scan: true);

        act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("High").And.Contain("1 in registry/org/web:1.1.0-rc.1 (grype)").And.Contain("DockerScanFailOn");
    }

    [Fact]
    public void CheckImages_Scanning_GivesTheBuildWhatWasFound_ForThePullRequestComment_EvenWhenItThenFails()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Critical, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner], Severity.High).CheckImages(makeSboms: false, scan: true);

        act.Should().Throw<BuildConfigurationException>();
        var scan = this._context.ImageScans.Should().ContainSingle().Which;
        scan.Image.Should().Be("registry/org/web:1.1.0-rc.1");
        scan.Scanner.Should().Be("grype");
        scan.Vulnerabilities.Should().ContainSingle().Which.Should().Be(new Nuke.Playbook.Scanning.ImageVulnerability("CVE-1", "Critical", "openssl", "3.0", "3.1"));
    }

    [Fact]
    public void CheckImages_Scanning_OfCleanImages_GivesTheBuildScansWithNothingFound_SoTheCommentCanTickThem()
    {
        this.Items(App("web"));

        this.Service([new FakeScanner("grype")]).CheckImages(makeSboms: false, scan: true);

        this._context.ImageScans.Should().ContainSingle().Which.Vulnerabilities.Should().BeEmpty();
    }

    // the archives are large: with many images, the one of each is removed before the next is saved
    [Fact]
    public void CheckImages_DoesTheBillAndTheScanOfAnImageTogether_ThenRemovesItsArchiveBeforeTheNextImageIsSaved()
    {
        this.Items(App("web"), App("api"));
        var archives = new RecordingArchives();
        var scanner = new FakeScanner("grype");

        this.Service([scanner], archives: archives).CheckImages(makeSboms: true, scan: true);

        archives.Events.Should().Equal("get registry/org/web:1.1.0-rc.1", "release registry/org/web:1.1.0-rc.1", "get registry/org/api:1.1.0-rc.1", "release registry/org/api:1.1.0-rc.1");
        this._cli.Calls.Where(c => c.StartsWith("sbom", StringComparison.Ordinal)).Should().HaveCount(2);
        scanner.Scanned.Should().Equal("registry/org/web:1.1.0-rc.1", "registry/org/api:1.1.0-rc.1");
    }

    [Fact]
    public void CheckImages_RemovesTheArchiveOfAnImageWhoseScanFailed()
    {
        this.Items(App("web"));
        var archives = new RecordingArchives();

        var act = () => this.Service([new FakeScanner("grype") { Failure = new InvalidOperationException("scanner broke") }], archives: archives).CheckImages(makeSboms: false, scan: true);

        act.Should().Throw<InvalidOperationException>();
        archives.Events.Should().Equal("get registry/org/web:1.1.0-rc.1", "release registry/org/web:1.1.0-rc.1");
    }

    [Fact]
    public void CheckImages_ForAnImageThisBuildDidNotChange_OnlyMakesTheBill_ItIsNotScanned()
    {
        this.Items(App("old", changed: false), App("web"));
        var scanner = new FakeScanner("grype");

        this.Service([scanner]).CheckImages(makeSboms: true, scan: true);

        scanner.Scanned.Should().Equal("registry/org/web:1.1.0-rc.1");
        this._cli.Calls.Should().Contain("pull registry/org/old:1.0.0").And.Contain(c => c.StartsWith("sbom registry/org/old", StringComparison.Ordinal));
    }

    [Fact]
    public void CheckImages_ScanningOnly_MakesNoBill()
    {
        this.Items(App("web"));

        this.Service([new FakeScanner("grype")]).CheckImages(makeSboms: false, scan: true);

        this._cli.Calls.Should().NotContain(c => c.StartsWith("sbom", StringComparison.Ordinal));
    }

    [Fact]
    public void CheckImages_KeepsTheFullReportOfEachScan_ForTheBuildsArtifacts()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Low, "zlib", "1", null)) { Report = """{"matches":["the scanner's own report"]}""" };

        this.Service([scanner]).CheckImages(makeSboms: false, scan: true);

        var file = this._fileSystem.AllFiles.Should().ContainSingle(f => f.Contains("scans", StringComparison.Ordinal) && f.EndsWith(".grype.json", StringComparison.Ordinal)).Which;
        this._fileSystem.File.ReadAllText(file).Should().Be("""{"matches":["the scanner's own report"]}""");
    }

    [Fact]
    public void CheckImages_Scanning_RemovesTheReportsOfAnEarlierBuild_TheyAreNotThisBuildsArtifacts()
    {
        this.Items(App("web"));
        var stale = ScanFiles.For(this._context.TempDir, "grype", "registry/org/gone:0.9.0");
        this._fileSystem.AddFile(stale, new MockFileData("old"));

        this.Service([new FakeScanner("grype")]).CheckImages(makeSboms: false, scan: true);

        this._fileSystem.File.Exists(stale).Should().BeFalse();
    }

    [Fact]
    public void CheckImages_ForAScannerWithNoReportOfItsOwn_KeepsWhatItFound()
    {
        this.Items(App("web"));

        this.Service([new FakeScanner("other", new ScanFinding("CVE-1", Severity.Low, "zlib", "1", null))]).CheckImages(makeSboms: false, scan: true);

        var file = this._fileSystem.AllFiles.Should().ContainSingle(f => f.EndsWith(".other.json", StringComparison.Ordinal)).Which;
        this._fileSystem.File.ReadAllText(file).Should().Contain("CVE-1");
    }

    [Fact]
    public void CheckImages_WhenALaterImageFailsToScan_StillGivesTheBuildWhatWasFoundInTheEarlierOnes()
    {
        this.Items(App("web"), App("api"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Low, "zlib", "1", null)) { FailOnImage = "registry/org/api:1.1.0-rc.1" };

        var act = () => this.Service([scanner]).CheckImages(makeSboms: false, scan: true);

        act.Should().Throw<InvalidOperationException>();
        this._context.ImageScans.Should().ContainSingle().Which.Image.Should().Be("registry/org/web:1.1.0-rc.1");
    }

    [Fact]
    public void CheckImages_MarksTheScansThatFailedTheBuild()
    {
        this.Items(App("web"), App("api"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.High, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner], Severity.High).CheckImages(makeSboms: false, scan: true);

        act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("artifacts");
        this._context.ImageScans.Should().OnlyContain(s => s.FailedBuild);
    }

    // a vulnerability nothing can be done about yet is reported, and does not fail the build
    [Fact]
    public void CheckImages_Scanning_AFindingThatHasNoFixDoesNotFailTheBuild_ThoughItIsAsSeriousAsTheThreshold()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Critical, "libc6", "2.36", null));

        var act = () => this.Service([scanner], Severity.Critical).CheckImages(makeSboms: false, scan: true);

        act.Should().NotThrow();
        var scan = this._context.ImageScans.Should().ContainSingle().Which;
        scan.FailedBuild.Should().BeFalse();
        scan.Vulnerabilities.Should().ContainSingle("it is still reported");
    }

    [Fact]
    public void CheckImages_Scanning_OnlyTheFindingsThatHaveAFixAreCountedInWhatFailedTheBuild()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner(
            "grype",
            new ScanFinding("CVE-1", Severity.Critical, "libc6", "2.36", null),
            new ScanFinding("CVE-2", Severity.Critical, "openssl", "3.0", "3.1"),
            new ScanFinding("CVE-3", Severity.High, "zlib", "1", "2"));

        var act = () => this.Service([scanner], Severity.Critical).CheckImages(makeSboms: false, scan: true);

        act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("that have a fix").And.Contain("1 in registry/org/web:1.1.0-rc.1 (grype)");
    }

    [Fact]
    public void CheckImages_Scanning_WithAThreshold_PassesWhenEveryFindingIsLessSerious()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Medium, "zlib", "1.2", null), new ScanFinding("CVE-3", Severity.Unknown, "x", "1", null));

        var act = () => this.Service([scanner], Severity.High).CheckImages(makeSboms: false, scan: true);

        act.Should().NotThrow();
    }

    // a release says what is known about all it ships: the images it promoted, at their new tags, and the ones it did not change, at the release they are at
    [Fact]
    public void CheckReleaseImages_ScansEveryImage_ChangedOrNot_PulledAtTheVersionItIsReleasedAt()
    {
        this.Items(App("web"), App("old", changed: false));
        var scanner = new FakeScanner("grype");

        this.Service([scanner]).CheckReleaseImages(makeSboms: false, scan: true);

        scanner.Scanned.Should().Equal("registry/org/web:1.1.0", "registry/org/old:1.0.0");
        this._cli.Calls.Should().Equal("pull registry/org/web:1.1.0", "save registry/org/web:1.1.0", "pull registry/org/old:1.0.0", "save registry/org/old:1.0.0");
    }

    [Fact]
    public void CheckReleaseImages_WhenTheBillsAreRemade_MakesTheBillOfEveryImageAtItsReleaseVersion()
    {
        this.Items(App("web"), App("old", changed: false));

        this.Service().CheckReleaseImages(makeSboms: true, scan: false);

        this._cli.Calls.Should().Contain(["sbom registry/org/web 1.1.0 -> web.docker.cdx.json", "sbom registry/org/old 1.0.0 -> old.docker.cdx.json"]);
    }

    [Fact]
    public void CheckReleaseImages_NeverFailsForWhatItFinds_TheReleaseIsMergedByNow_ButGivesItToTheBuild()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype", new ScanFinding("CVE-1", Severity.Critical, "openssl", "3.0", "3.1"));

        var act = () => this.Service([scanner], Severity.Low).CheckReleaseImages(makeSboms: false, scan: true);

        act.Should().NotThrow();
        var scan = this._context.ImageScans.Should().ContainSingle().Which;
        scan.Image.Should().Be("registry/org/web:1.1.0");
        scan.FailedBuild.Should().BeFalse();
        scan.Vulnerabilities.Should().ContainSingle().Which.Id.Should().Be("CVE-1");
    }

    [Fact]
    public void CheckReleaseImages_KeepsTheFullReportOfEachScan_ForTheRelease()
    {
        this.Items(App("web"));
        var scanner = new FakeScanner("grype") { Report = "{\"matches\":[]}" };

        this.Service([scanner]).CheckReleaseImages(makeSboms: false, scan: true);

        this._fileSystem.File.ReadAllText(ScanFiles.For(this._context.TempDir, "grype", "registry/org/web:1.1.0")).Should().Be("{\"matches\":[]}");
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

        this.Service().BuildBaseImages(forPush: false);

        this._cli.BuiltBaseImages.Should().Equal("sdk");
    }

    [Fact]
    public void BuildBaseImages_AddsAnUnchangedBaseImageAChangedApplicationImageBuildsFrom()
    {
        this.Items(Base("sdk", changed: false), App("web", localBase: "sdk"));

        this.Service().BuildBaseImages(forPush: false);

        this._cli.BuiltBaseImages.Should().Equal("sdk");
    }

    [Fact]
    public void BuildBaseImages_ABaseImageThatIsAlreadyDueIsNotAddedTwice()
    {
        this.Items(Base("sdk"), App("web", localBase: "SDK"));

        this.Service().BuildBaseImages(forPush: false);

        this._cli.BuiltBaseImages.Should().Equal("sdk");
    }

    [Fact]
    public void BuildBaseImages_ALocalBaseThatDoesNotExist_FailsTheBuild()
    {
        this.Items(App("web", localBase: "nowhere"), App("api", localBase: "gone"));

        var act = () => this.Service().BuildBaseImages(forPush: false);

        act.Should().Throw<Exception>().WithMessage("Application images listed base images that could not be found: nowhere, gone");
        this._cli.BuiltBaseImages.Should().BeEmpty();
    }

    [Fact]
    public void BuildAppImages_BuildsTheChangedApplicationImagesAgainstTheirLocalBase()
    {
        this.Items(Base("sdk"), App("web", localBase: "sdk"), App("api"), App("old", changed: false));

        this.Service().BuildAppImages(forPush: false);

        this._cli.BuiltAppImages.Should().Equal("web", "api");
        this._cli.ResolvedBases.Should().Equal("registry/org/sdk:1.1.0-rc.1", null);
    }

    // what is pushed is what was built, loaded, checked and scanned: it is not built again
    [Fact]
    public void PublishImages_PushesTheChangedImagesThatWereLoaded_WithoutBuildingThemAgain()
    {
        this.Items(Base("sdk"), App("web"), App("old", changed: false));

        this.Service().PublishImages();

        this._cli.PushedLoaded.Should().Equal("sdk", "web");
        this._cli.BuiltBaseImages.Should().BeEmpty();
        this._cli.BuiltAppImages.Should().BeEmpty();
        this._cli.BuiltForPush.Should().BeEmpty();
    }

    [Fact]
    public void BuildAppImages_ForAPush_BuildsThemWithTheProvenanceAndTheCacheOfAPushedImage_WhenDockerKeepsAttestations()
    {
        this.Items(Base("sdk"), App("web", localBase: "sdk"));

        this.Service().BuildAppImages(forPush: true);

        this._cli.BuiltForPush.Should().Equal(("web", true));
        this._cli.BuiltAppImages.Should().BeEmpty("it is not the plain build");
        this._cli.ResolvedBases.Should().Equal("registry/org/sdk:1.1.0-rc.1");
    }

    [Fact]
    public void BuildBaseImages_ForAPush_BuildsThemTheSameWay()
    {
        this.Items(Base("sdk"));

        this.Service().BuildBaseImages(forPush: true);

        this._cli.BuiltForPush.Should().Equal(("sdk", true));
    }

    [Fact]
    public void BuildAppImages_ForAPush_WithoutTheContainerdImageStore_BuildsWithoutProvenance_BecauseTheLoadedImageCannotKeepIt()
    {
        this.Items(App("web"));
        this._cli.Containerd = false;

        this.Service().BuildAppImages(forPush: true);

        this._cli.BuiltForPush.Should().Equal(("web", false));
    }

    [Fact]
    public void BuildAppImages_NotForAPush_IsTheBuildItWas_NoProvenanceAndNoCacheWritten()
    {
        this.Items(App("web"));

        this.Service().BuildAppImages(forPush: false);

        this._cli.BuiltAppImages.Should().Equal("web");
        this._cli.BuiltForPush.Should().BeEmpty();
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

    private sealed class RecordingArchives : IImageArchives
    {
        public List<string> Events { get; } = [];

        public AbsolutePath Get(string image, bool pullFirst)
        {
            this.Events.Add($"get {image}");
            return (AbsolutePath)"/tmp/test-build/docker/image-cache/image.tar";
        }

        public void Release(string image) => this.Events.Add($"release {image}");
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

        public string? Report { get; init; }

        public Exception? Failure { get; init; }

        public string? FailOnImage { get; init; }

        public ScanResult Scan(ImageToScan image)
        {
            if (this.Failure != null || string.Equals(image.Image, this.FailOnImage, StringComparison.Ordinal))
            {
                throw this.Failure ?? new InvalidOperationException("scanner broke");
            }

            this.Scanned.Add(image.Image);
            this.Archives.Add(image.Archive);
            return new ScanResult(this.Name, image.Image, this._findings) { Report = this.Report };
        }
    }

    private sealed class FakeDockerCli : IDockerCli
    {
        public List<(string User, string Token, string Registry)> Logins { get; } = [];
        public List<string> BuiltBaseImages { get; } = [];
        public List<string> BuiltAppImages { get; } = [];
        public List<string?> ResolvedBases { get; } = [];
        public List<string> PushedLoaded { get; } = [];
        public List<(string Name, bool Provenance)> BuiltForPush { get; } = [];
        public bool Containerd { get; set; } = true;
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

        public void BuildAndLoadForPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase, bool provenance)
            where T : DockerImage
        {
            foreach (var action in images.SelectMany(i => i.Actions))
            {
                this.BuiltForPush.Add((action.Name, provenance));
                if (typeof(T) != typeof(BaseImage))
                {
                    this.ResolvedBases.Add(resolveLocalBase?.Invoke(action));
                }
            }
        }

        public void PushLoaded<T>(IReadOnlyCollection<VersionedBuildItem<T>> images)
            where T : DockerImage => this.PushedLoaded.AddRange(Names(images));

        public bool UsesContainerdImageStore() => this.Containerd;

        public void Retag(string sourceImage, IReadOnlyCollection<string> targetImages) => this.Calls.Add($"retag {sourceImage} as {string.Join(", ", targetImages)}");

        public void Pull(string image) => this.Calls.Add($"pull {image}");

        public void Tag(string sourceImage, string targetImage) => this.Calls.Add($"tag {sourceImage} {targetImage}");

        public void Push(string image) => this.Calls.Add($"push {image}");

        public void Save(string image, AbsolutePath archive) => this.Calls.Add($"save {image}");

        public void GenerateSbom(AbsolutePath archive, AbsolutePath outputFile, string name, string version) => this.Calls.Add($"sbom {name} {version} -> {outputFile.Name}");
    }
}
