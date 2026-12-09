using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.EndToEnd.Harness.Fakes;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// Software bills of materials, which the build definition has to ask for by naming their package. A release candidate makes one for each package, each
// application and each image of the repository, changed or not, and packs them all into that package, which is pushed with the rest. Promotion makes the package
// the release's, with the versions inside it changed to match, and attaches the files to the GitHub release; when the candidate pushed no package, the release
// makes the bills itself. A release with a scanner scans every image again and puts what it found on the GitHub release. Branch and pull request builds make none.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class SbomEndToEndTests
{
    private const string PackageId = "Demo.sbom";

    private readonly ITestOutputHelper _output;

    public SbomEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static PackageScenario Scenario(string? sbomPackageId = PackageId, string fixture = "PackageKinds/Library")
    {
        var scenario = new PackageScenario(fixture: fixture);
        scenario.Fixture.SbomPackageId = sbomPackageId;
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.WithParameter("NugetFeed", "https://nuget.example/v3").WithParameter("NugetToken", "FEED-TOKEN")
            .WithParameter("SbomFeed", "https://sbom.example/v3").WithParameter("SbomToken", "SBOM-TOKEN");
        return scenario;
    }

    private E2EResult Run(PackageScenario scenario)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run();
        this._output.WriteLine(result.Log);
        return result;
    }

    private E2EResult Promote(PackageScenario scenario, long runId, bool expectingFailure = false)
    {
        var build = scenario.PushBuild("main", runId: runId);
        build = expectingFailure ? build.Expecting("Promote").ExpectingFailure("CoreWorkflowTasks") : build.Expecting("Promote");
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(PlaybookTarget.Promote);
        this._output.WriteLine(result.Log);
        return result;
    }

    // the entries of the package the build pushed under that name
    private static string[] Entries(PackageScenario scenario, string fileNamePattern)
    {
        var (name, content) = scenario.NugetPush.Pushed.Should().ContainSingle(p => System.Text.RegularExpressions.Regex.IsMatch(p.Key, fileNamePattern, System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1))).Which;
        using var archive = new ZipArchive(new MemoryStream(content));
        return archive.Entries.Select(e => e.FullName).Where(e => e.StartsWith("sbom/", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void AReleaseCandidate_MakesTheSbomOfAPackage_AndPacksItIntoTheNamedPackage_AndNoOtherPackage()
    {
        using var scenario = Scenario();
        scenario.DotNet.WritePackages = true;

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetSbom", "DotNetNugetPack", "NugetSbomPublish"));

        result.ExitCode.Should().Be(0, result.Log);
        var sbom = scenario.DotNet.Sboms.Should().ContainSingle().Which;
        sbom.Name.Should().Be("Lib");
        sbom.Version.Should().MatchRegex(@"^1\.1\.0-rc\.\d+$");
        sbom.File.Name.Should().Be("Lib.dotnet.cdx.json");
        Entries(scenario, @"^Demo\.sbom\.1\.1\.0-rc\.\d+\.nupkg$").Should().Equal("sbom/dotnet/Lib.dotnet.cdx.json");
        var others = scenario.NugetPush.Pushed.Where(p => !p.Key.StartsWith(PackageId, StringComparison.Ordinal)).ToArray();
        others.Should().NotBeEmpty("the library itself was pushed");
        foreach (var other in others)
        {
            using var archive = new ZipArchive(new MemoryStream(other.Value));
            archive.Entries.Select(e => e.FullName).Should().NotContain(e => e.StartsWith("sbom/", StringComparison.Ordinal), "only the SBOM package carries them");
        }
    }

    [Fact]
    public void AReleaseCandidateOfAnExecutableShippedAsAnImage_MakesBothTheSbomOfTheApplicationAndOfTheImage()
    {
        using var scenario = Scenario(fixture: "PackageKinds/Executable");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DotNetSbom", "DockerImageChecks", "NugetSbomPublish", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().ContainSingle("the application's own dependencies, which an image scan cannot read from the image");
        scenario.Docker.Sboms.Should().ContainSingle();
        Entries(scenario, @"^Demo\.sbom\.1\.1\.0-rc\.\d+\.nupkg$").Should().HaveCount(2).And.Contain(e => e.StartsWith("sbom/dotnet/", StringComparison.Ordinal)).And.Contain(e => e.StartsWith("sbom/docker/", StringComparison.Ordinal));
        scenario.Docker.Saved.Should().ContainSingle();
        scenario.Docker.Pulled.Should().BeEmpty("the image was built here");
    }


    // the bill of an image is made from the image, which has to be built and loaded first, and the package that holds the bills from all of them
    [Fact]
    public void TheBillsAreMadeAfterEverythingIsPackaged_AndPackedAfterAllOfThemAreMade()
    {
        using var scenario = Scenario(fixture: "PackageKinds/Executable");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DotNetSbom", "DockerImageChecks", "NugetSbomPublish", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        var order = result.TargetOrder;

        order.ToList().IndexOf("DockerImageChecks").Should().BeGreaterThan(order.ToList().IndexOf("DockerBuildAppImages"), "the bill of an image is made from the image");
        order.ToList().IndexOf("DotNetSbom").Should().BeGreaterThan(order.ToList().IndexOf("DockerBuildAppImages"), "the bills are made once everything is packaged");

        foreach (var made in new[] { "DotNetSbom", "DockerImageChecks" })
        {
            order.ToList().IndexOf("NugetSbomPublish").Should().BeGreaterThan(order.ToList().IndexOf(made), $"the package holds the bill from {made}");
        }
    }

    [Fact]
    public void WithoutAnOctopusPlugin_AFeedAndATokenOfTheirOwnAreRequiredInCi()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.SbomPackageId = PackageId;
        scenario.PushBuild("release-1.1.0", runId: 101);

        scenario.ExpectingFailure("CoreBoot");
        var result = scenario.Run();

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Sbom Feed is required").And.Contain("NUKE_SBOMFEED");
    }

    [Fact]
    public void WithoutAnOctopusPlugin_TheFeedIsNotRequiredWhenTheBuildDefinitionDoesNotAskForBillsOfMaterials()
    {
        using var scenario = new PackageScenario();

        var result = this.Run(scenario.PushBuild("feat/thing", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
    }

    [Fact]
    public void WhenTheBuildDefinitionDoesNotNameAPackage_ThereAreNoSbomsAndNoPackage()
    {
        using var scenario = Scenario(sbomPackageId: null);

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().BeEmpty();
        scenario.NugetPush.Pushed.Keys.Should().NotContain(k => k.StartsWith(PackageId, StringComparison.Ordinal));
    }

    [Fact]
    public void ABranchBuild_MakesNone_EvenWhenAsked()
    {
        using var scenario = Scenario();

        var result = this.Run(scenario.PushBuild("feat/thing", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().BeEmpty();
        scenario.NugetPush.Pushed.Keys.Should().NotContain(k => k.StartsWith(PackageId, StringComparison.Ordinal));
    }


    // a local build on a release branch is a release candidate as far as the version goes, but it only makes the bills when asked to
    private static PackageScenario LocalReleaseBranchScenario(bool localSbom)
    {
        var scenario = new PackageScenario(type: WarGameType.Local);
        scenario.Fixture.SbomPackageId = PackageId;
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("release-1.1.0", scenario.Fixture.Root);
        if (localSbom)
        {
            scenario.Fixture.WithParameter("LocalSbom", "true");
        }

        return scenario;
    }

    [Fact]
    public void ALocalBuildOfAReleaseBranch_MakesNone_WithoutLocalSbom()
    {
        using var scenario = LocalReleaseBranchScenario(localSbom: false);

        var result = this.Run(scenario.Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().BeEmpty();
    }

    [Fact]
    public void ALocalBuildOfAReleaseBranch_WithLocalSbom_MakesThemAndPacksThePackage_ButDoesNotPushIt()
    {
        using var scenario = LocalReleaseBranchScenario(localSbom: true);

        var result = this.Run(scenario.Expecting("DotNetSbom", "NugetSbomPublish"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().ContainSingle().Which.Name.Should().Be("Lib");
        scenario.NugetPush.Pushed.Should().BeEmpty("a local build only pushes with --localNugetPush");
        result.Log.Should().Contain("made but not pushed");
    }

    [Fact]
    public void ALocalBuildOfAnyBranch_WithLocalSbom_MakesThem_SoTheyCanBeTriedOut()
    {
        using var scenario = new PackageScenario(type: WarGameType.Local);
        scenario.Fixture.SbomPackageId = PackageId;
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("work/trying-it", scenario.Fixture.Root);
        scenario.Fixture.WithParameter("LocalSbom", "true");

        var result = this.Run(scenario.Expecting("DotNetSbom", "NugetSbomPublish"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().ContainSingle().Which.Name.Should().Be("Lib");
        result.Log.Should().Contain("made but not pushed");
    }

    [Fact]
    public void ALocalBuildWithLocalSbom_MakesTheDotnetOnesForEverythingEvenWhenNothingChanged()
    {
        using var scenario = new PackageScenario(type: WarGameType.Local);
        scenario.Fixture.SbomPackageId = PackageId;
        scenario.Fixture.Git.ChangedFiles = [];
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("work/trying-it", scenario.Fixture.Root);
        scenario.Fixture.WithParameter("LocalSbom", "true");

        var result = this.Run(scenario.Expecting("DotNetSbom"));

        result.ExitCode.Should().Be(0, result.Log);
        var sbom = scenario.DotNet.Sboms.Should().ContainSingle().Which;
        sbom.Name.Should().Be("Lib");
        sbom.Version.Should().Be("1.0.0", "it did not change, so it is at the version it was released at");
    }

    // the bills of materials of a release are of the whole repository, not only of what it changed
    [Fact]
    public void AReleaseCandidateThatChangedNothing_StillMakesTheDotnetSbomOfEveryItem_AtTheVersionItIsAt()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.ChangedFiles = [];

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetSbom"));

        result.ExitCode.Should().Be(0, result.Log);
        var sbom = scenario.DotNet.Sboms.Should().ContainSingle().Which;
        sbom.Name.Should().Be("Lib");
        sbom.Version.Should().Be("1.0.0", "it did not change, so it is at the version it was released at");
    }

    [Fact]
    public void APullRequestBuild_MakesNone_EvenWhenAsked()
    {
        using var scenario = Scenario();

        var result = this.Run(scenario.PullRequestBuild("feat/thing", "release-1.1.0", number: 5).Expecting("CoreWorkflowTasks"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.DotNet.Sboms.Should().BeEmpty();
    }

    [Fact]
    public void WhenTheSbomToolFails_TheBuildFailsBeforeAnythingIsPushed()
    {
        using var scenario = Scenario();
        scenario.DotNet.SbomException = new InvalidOperationException("no CycloneDX tool");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack").ExpectingFailure("DotNetSbom"));

        result.ExitCode.Should().NotBe(0);
        scenario.NugetPush.Pushed.Should().BeEmpty("nothing is pushed when a bill of materials that was asked for could not be made");
    }

    // release 1.1.0 as it stands when the promote workflow is about to run, its candidate made with bills of materials
    private PackageScenario ReadyToPromote(string fixture = "PackageKinds/Library")
    {
        var scenario = Scenario(fixture: fixture);
        scenario.DotNet.WritePackages = true;
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("NugetSbomPublish")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        return scenario;
    }

    [Fact]
    public void Promotion_PushesTheSbomPackageAtTheReleaseVersion_AndAttachesItsFilesToTheRelease_WithTheVersionsChanged()
    {
        using var scenario = this.ReadyToPromote();

        var result = this.Promote(scenario, runId: 103);

        result.ExitCode.Should().Be(0, result.Log);
        Entries(scenario, @"^Demo\.sbom\.1\.1\.0\.nupkg$").Should().Equal("sbom/dotnet/Lib.dotnet.cdx.json");
        var asset = scenario.Fixture.Github.ReleaseAssets.Should().ContainSingle().Which;
        asset.Key.Should().Be(("1.1.0", "Lib.dotnet.cdx.json"));
        asset.Value.Should().Contain("\"version\": \"1.1.0\"").And.NotContain("-rc.");
        scenario.Fixture.Github.PublishedReleases.Should().Equal("1.1.0");
    }

    [Fact]
    public void Promotion_OfAnImage_AttachesTheApplicationsAndTheImagesSbomFromThePackage_AndPullsNothingWithoutAScanner()
    {
        using var scenario = this.ReadyToPromote("PackageKinds/Executable");
        scenario.Docker.Saved.Clear();
        scenario.Docker.Pulled.Clear();

        var result = this.Promote(scenario, runId: 103);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.ReleaseAssets.Keys.Select(k => k.Name).Should().HaveCount(2).And.Contain(n => n.EndsWith(".dotnet.cdx.json", StringComparison.Ordinal)).And
            .Contain(n => n.EndsWith(".docker.cdx.json", StringComparison.Ordinal));
        scenario.Fixture.Github.ReleaseAssets.Values.Should().NotContain(v => v.Contains("-rc.", StringComparison.Ordinal));
        scenario.Docker.Saved.Should().BeEmpty("the bills are carried in the package, and with no scanner there is nothing to look at the images for");
        scenario.Docker.Pulled.Should().BeEmpty();
    }

    // the release says what is known about every image it ships on the day it ships, and a finding never stops it: it is merged by now
    [Fact]
    public void Promotion_WithAScanner_ScansTheImageAtItsReleaseTag_AndPutsTheCountsInTheReleaseAndTheReportOnIt_WithoutFailing()
    {
        using var scenario = this.ReadyToPromote("PackageKinds/Executable");
        var scanner = new FakeDockerScanner("fake-scanner", new ScanFinding("CVE-2026-1", Severity.Critical, "openssl", "3.0.1", "3.0.2"));
        scenario.Scanners.Add(scanner);

        var result = this.Promote(scenario, runId: 103);

        result.ExitCode.Should().Be(0, result.Log);
        scanner.Scanned.Should().ContainSingle().Which.Should().EndWith(":1.1.0");
        scenario.Docker.Pulled.Should().ContainSingle("promotion only tags the image in the registry, so it is pulled to be looked at");
        scenario.Fixture.Github.ReleaseAssets.Keys.Select(k => k.Name).Should().Contain(n => n.EndsWith(".fake-scanner.json", StringComparison.Ordinal));
        scenario.Fixture.Github.CreateReleaseCalls.Should().ContainSingle().Which.Body.Should().Contain("Image Scanning").And.Contain("1 Critical").And.Contain("attached to this release");
    }

    [Fact]
    public void AReleaseWhoseSbomCouldNotBeAttached_IsFinishedByRunningItAgain_WithTheAssetAttachedOnceAndTheReleasePublishedLast()
    {
        using var scenario = this.ReadyToPromote();
        scenario.Fixture.Github.Faults.FailOnce("github attach Lib.dotnet.cdx.json");

        this.Promote(scenario, runId: 103, expectingFailure: true).ExitCode.Should().NotBe(0);
        scenario.Fixture.Github.PublishedReleases.Should().BeEmpty("the release is published after everything else, so a failed attachment never publishes it");

        var again = this.Promote(scenario, runId: 104);

        again.ExitCode.Should().Be(0, again.Log);
        scenario.Fixture.Github.AttachCalls.Should().ContainSingle();
        scenario.Fixture.Github.PublishedReleases.Should().Equal("1.1.0");
    }
}
