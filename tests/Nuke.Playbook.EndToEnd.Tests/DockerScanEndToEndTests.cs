using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Grype.Cli;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.EndToEnd.Tests.Fakes;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// Image scanning: a build that has a scanner scans the images it made in CI, always, before any is pushed, and a local build only does with --localDockerScan.
// What is found is reported, and only fails the build when DockerScanFailOn says which severity does. [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class DockerScanEndToEndTests
{
    private static readonly ScanFinding _critical = new("CVE-2026-1", Severity.Critical, "openssl", "3.0.1", "3.0.2");
    private static readonly ScanFinding _low = new("CVE-2026-2", Severity.Low, "zlib", "1.2.1", null);

    private readonly ITestOutputHelper _output;

    public DockerScanEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static PackageScenario CiScenario(params ScanFinding[] findings)
    {
        var scenario = new PackageScenario(fixture: "PackageKinds/Executable");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Scanners.Add(new FakeDockerScanner("fake-scanner", findings));
        return scenario;
    }

    private E2EResult Run(PackageScenario scenario)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run();
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public void InCi_ABuildWithAScanner_ScansTheImagesItMade_AfterTheyAreBuiltAndBeforeTheyArePushed()
    {
        using var scenario = CiScenario(_low);

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerScan", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Scanners.Single().Scanned.Should().ContainSingle();
        result.TargetOrder.ToList().IndexOf("DockerScan").Should().BeGreaterThan(result.TargetOrder.ToList().IndexOf("DockerBuildAppImages"));
        result.TargetOrder.ToList().IndexOf("DockerScan").Should().BeLessThan(result.TargetOrder.ToList().IndexOf("DockerPublishImages"), "an image is not pushed before it is scanned");
        result.Log.Should().Contain("fake-scanner found 1 vulnerabilities").And.Contain("1 Low");
        scenario.Docker.Saved.Should().ContainSingle("the archive is shared with the bill of materials, so the image is saved once");
    }

    [Fact]
    public void InCi_FindingsOnlyFailTheBuild_WhenDockerScanFailOnSaysSo()
    {
        using var scenario = CiScenario(_critical);

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, "what is found is reported, and the build is not failed unless it was told which severity fails it");
        result.Log.Should().Contain("1 Critical");
    }

    [Fact]
    public void InCi_WithAThresholdAndAFindingAtLeastThatSerious_FailsTheBuildBeforeAnythingIsPushed()
    {
        using var scenario = CiScenario(_critical, _low);
        scenario.Fixture.WithParameter("DockerScanFailOn", "high");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages").ExpectingFailure("DockerScan"));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Image scanning found vulnerabilities of High severity or worse").And.Contain("(fake-scanner)");
        result.StatusOf("DockerPublishImages").Should().NotBe("Succeeded");
        scenario.Docker.BuiltAndPushed.Should().BeEmpty();
    }

    [Fact]
    public void InCi_WithAThresholdAbove_EveryFinding_PassesAndPushes()
    {
        using var scenario = CiScenario(_low);
        scenario.Fixture.WithParameter("DockerScanFailOn", "high");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerScan", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
    }

    [Fact]
    public void ThePullRequestsLastComment_ListsWhatTheScanFound_OrATickWhenItFoundNothing_AndHasNoSectionWithoutAScanner()
    {
        foreach (var (findings, expected) in new[] { (new[] { _critical }, "[CVE-2026-1](https://nvd.nist.gov/vuln/detail/CVE-2026-1)"), (System.Array.Empty<ScanFinding>(), "### ✅ No vulnerabilities found") })
        {
            using var scenario = CiScenario(findings);
            scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerScan");

            var result = this.Run(scenario);

            result.ExitCode.Should().Be(0, result.Log);
            scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().Contain("Image Scanning").And.Contain(expected);
        }

        using var without = new PackageScenario(fixture: "PackageKinds/Executable");
        without.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        without.PullRequestBuild("feat/scan", "release-1.1.0", 7);

        this.Run(without).ExitCode.Should().Be(0);
        without.Fixture.Github.UpsertCommentCalls.Last().Body.Should().NotContain("Image Scanning");
    }

    // the candidate records what it found in the tag the versioning pull request reads, and that pull request shows it
    [Fact]
    public void TheVersioningPullRequest_ShowsWhatTheReleaseCandidateFound()
    {
        using var scenario = CiScenario(_critical, _low);

        var candidate = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerScan", "CoreWorkflowTasks"));
        candidate.ExitCode.Should().Be(0, candidate.Log);
        scenario.Fixture.Git.GetTagMessage("1.1.0-components").Should().Contain("CVE-2026-1").And.Contain("ImageScans");

        scenario.Scanners.Clear();
        var versioning = this.Run(scenario.PullRequestBuild("release-1.1.0", "main", 8).Expecting("CoreWorkflowTasks"));

        versioning.ExitCode.Should().Be(0, versioning.Log);
        versioning.StatusOf("DockerScan").Should().NotBe("Succeeded", "the versioning pull request scans nothing: it shows what the candidate found");
        var comment = scenario.Fixture.Github.UpsertCommentCalls.Last().Body;
        comment.Should().Contain("Image Scanning").And.Contain("[CVE-2026-1](https://nvd.nist.gov/vuln/detail/CVE-2026-1)").And.Contain("1 CRITICAL, 1 LOW");
    }

    [Fact]
    public void ABuildWithNoScanner_HasNoScan()
    {
        using var scenario = new PackageScenario(fixture: "PackageKinds/Executable");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        result.StatusOf("DockerScan").Should().Be("Skipped");
    }

    [Fact]
    public void ALocalBuild_DoesNotScan_WithoutLocalDockerScan()
    {
        using var scenario = LocalScenario(localDockerScan: false);

        var result = this.Run(scenario.Expecting("DockerBuildAppImages"));

        result.ExitCode.Should().Be(0, result.Log);
        result.StatusOf("DockerScan").Should().Be("Skipped");
        scenario.Scanners.Single().Scanned.Should().BeEmpty();
    }

    [Fact]
    public void ALocalBuild_WithLocalDockerScan_Scans()
    {
        using var scenario = LocalScenario(localDockerScan: true);

        var result = this.Run(scenario.Expecting("DockerBuildAppImages", "DockerScan"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Scanners.Single().Scanned.Should().ContainSingle();
    }

    private static PackageScenario LocalScenario(bool localDockerScan)
    {
        var scenario = new PackageScenario(fixture: "PackageKinds/Executable", type: WarGameType.Local);
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/scan", scenario.Fixture.Root);
        scenario.Fixture.WithParameter("FakeDockerAvailable", "true").WithParameter("DockerRegistry", "ghcr.io/acme").WithParameter("DockerOrg", "acme");
        scenario.Scanners.Add(new FakeDockerScanner());
        if (localDockerScan)
        {
            scenario.Fixture.WithParameter("LocalDockerScan", "true");
        }

        return scenario;
    }

    private const string CriticalReport = """
        {"matches":[
          {"vulnerability":{"id":"CVE-2026-9","severity":"Critical","fix":{"versions":["3.0.2"],"state":"fixed"}},"artifact":{"name":"openssl","version":"3.0.1"}},
          {"vulnerability":{"id":"CVE-2026-8","severity":"Low","fix":{"versions":[],"state":"not-fixed"}},"artifact":{"name":"zlib","version":"1.2.1"}}]}
        """;

    // the plugin itself, with only the Grype command line faked: it registers its scanner with the Docker plugin's, which scans and decides
    [Fact]
    public void WithTheGrypePlugin_TheScannerIsGrype_AndItsReportIsWhatTheBuildActsOn()
    {
        using var scenario = new PackageScenario(fixture: "PackageKinds/Executable");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.WithParameter("DockerScanFailOn", "critical");
        var grype = new FakeGrypeCli { Report = CriticalReport };
        scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages").ExpectingFailure("DockerScan");

        scenario.Fixture.Output = this._output;
        var result = scenario.Run<GrypeBuild>(configure: (container, _) => container.RegisterInstance<IGrypeCli>(grype));
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        grype.Scanned.Should().ContainSingle();
        result.Log.Should().Contain("Grype found 2 vulnerabilities").And.Contain("1 in ").And.Contain("(Grype)").And.Contain("CVE-2026-9");
        scenario.Docker.BuiltAndPushed.Should().BeEmpty();
    }
}
