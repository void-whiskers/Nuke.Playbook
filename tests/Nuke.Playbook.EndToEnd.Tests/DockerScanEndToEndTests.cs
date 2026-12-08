using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Grype.Cli;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.EndToEnd.Harness.Fakes;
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
    private static readonly ScanFinding _criticalWithNoFix = new("CVE-2026-5450", Severity.Critical, "libc6", "2.36", null);
    private static readonly ScanFinding _high = new("CVE-2026-3", Severity.High, "libc6", "2.36", null);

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

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerImageChecks", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Scanners.Single().Scanned.Should().ContainSingle();
        result.TargetOrder.ToList().IndexOf("DockerImageChecks").Should().BeGreaterThan(result.TargetOrder.ToList().IndexOf("DockerBuildAppImages"));
        result.TargetOrder.ToList().IndexOf("DockerImageChecks").Should().BeLessThan(result.TargetOrder.ToList().IndexOf("DockerPublishImages"), "an image is not pushed before it is scanned");
        result.Log.Should().Contain("fake-scanner found 1 vulnerabilities").And.Contain("1 Low");
        scenario.Docker.Saved.Should().ContainSingle("the archive is shared with the bill of materials, so the image is saved once");
    }

    [Fact]
    public void InCi_ByDefault_ACriticalFindingFailsTheBuild_AndNothingIsPushed()
    {
        using var scenario = CiScenario(_critical);

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages").ExpectingFailure("DockerImageChecks"));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Image scanning found vulnerabilities of Critical severity or worse").And.Contain("DockerScanFailOn");
        scenario.Docker.PushedLoaded.Should().BeEmpty();
    }

    [Fact]
    public void InCi_ByDefault_ACriticalFindingThatHasNoFixOnlyIsReported_ThereIsNothingToDoAboutIt()
    {
        using var scenario = CiScenario(_criticalWithNoFix);
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerImageChecks");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("no fix yet");
        scenario.Fixture.Github.CheckRuns.Should().ContainSingle().Which.Conclusion.Should().Be(Nuke.Playbook.Cli.CheckRunConclusion.Neutral);
    }

    [Fact]
    public void InCi_ByDefault_AFindingThatIsLessThanCriticalOnlyIsReported()
    {
        using var scenario = CiScenario(_high);

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("1 High");
    }

    [Fact]
    public void InCi_WithDockerScanFailOnNone_EvenACriticalFindingIsOnlyReported()
    {
        using var scenario = CiScenario(_critical);
        scenario.Fixture.WithParameter("DockerScanFailOn", "none");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("1 Critical");
    }

    [Fact]
    public void InCi_WithAThresholdAndAFindingAtLeastThatSerious_FailsTheBuildBeforeAnythingIsPushed()
    {
        using var scenario = CiScenario(_critical, _low);
        scenario.Fixture.WithParameter("DockerScanFailOn", "high");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages").ExpectingFailure("DockerImageChecks"));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Image scanning found vulnerabilities of High severity or worse").And.Contain("(fake-scanner)");
        result.StatusOf("DockerPublishImages").Should().NotBe("Succeeded");
        scenario.Docker.PushedLoaded.Should().BeEmpty();
    }

    [Fact]
    public void InCi_WithAThresholdAbove_EveryFinding_PassesAndPushes()
    {
        using var scenario = CiScenario(_low);
        scenario.Fixture.WithParameter("DockerScanFailOn", "high");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerImageChecks", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
    }

    // the pull request comment counts what was found, and the list is in a check on the pull request's commit
    [Fact]
    public void ThePullRequest_GetsACheckListingWhatTheScanFound_AndACommentCountingIt()
    {
        using var scenario = CiScenario(_high, _low);
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerImageChecks");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var check = scenario.Fixture.Github.CheckRuns.Should().ContainSingle().Which;
        check.Commit.Should().Be(scenario.Fixture.Github.PullRequestHeadCommit, "a pull request's checks are shown on its head, not on the merge commit the build is of");
        check.Name.Should().StartWith("Image scan: ");
        check.Text.Should().Contain("[CVE-2026-3](https://nvd.nist.gov/vuln/detail/CVE-2026-3)");
        check.Title.Should().StartWith("⚠️", "what was found but did not fail the build");
        check.Conclusion.Should().Be(Nuke.Playbook.Cli.CheckRunConclusion.Neutral);
        var comment = scenario.Fixture.Github.UpsertCommentCalls.Last().Body;
        comment.Should().Contain("Image Scanning").And.Contain("🟧 1 High").And.Contain("[list](https://github.com/acme/lib/runs/1)").And.NotContain("CVE-2026-3", "the list is not in the comment");
    }

    [Fact]
    public void ThePullRequest_OfCleanImages_GetsATickInTheComment_AndAPassingCheck()
    {
        using var scenario = CiScenario();
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerImageChecks");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.CheckRuns.Should().ContainSingle().Which.Conclusion.Should().Be(Nuke.Playbook.Cli.CheckRunConclusion.Success);
        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().Contain("Image Scanning").And.Contain("### ✅ No vulnerabilities found");
    }

    [Fact]
    public void ABuildWithNoScanner_HasNoImageScanningSection_AndMakesNoCheck()
    {
        using var scenario = new PackageScenario(fixture: "PackageKinds/Executable");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7);

        this.Run(scenario).ExitCode.Should().Be(0);

        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().NotContain("Image Scanning");
        scenario.Fixture.Github.CheckRuns.Should().BeEmpty();
    }

    [Fact]
    public void WhenTheTokenMayNotWriteChecks_TheBuildStillPasses_AndTheCommentHasTheCountsWithoutALinkToAList()
    {
        using var scenario = CiScenario(_high);
        scenario.Fixture.Github.CheckRunFailure = new Octokit.ApiException("Resource not accessible by integration", System.Net.HttpStatusCode.Forbidden);
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerImageChecks");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("checks: write");
        var comment = scenario.Fixture.Github.UpsertCommentCalls.Last().Body;
        comment.Should().Contain("🟧 1 High").And.NotContain("[list]");
    }

    [Fact]
    public void ABuildThatFailsBecauseOfWhatWasFound_HasACheckThatFailed_AndACommentThatSaysSo()
    {
        using var scenario = CiScenario(_critical);
        scenario.Fixture.WithParameter("DockerScanFailOn", "high");
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerBuildAppImages").ExpectingFailure("DockerImageChecks");

        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        scenario.Fixture.Github.CheckRuns.Should().ContainSingle().Which.Conclusion.Should().Be(Nuke.Playbook.Cli.CheckRunConclusion.Failure);
        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().Contain("Image Scanning").And.Contain("❌").And.Contain("🟥 1 Critical");
    }

    [Fact]
    public void TheScannersFullReport_IsKeptForTheBuildsArtifacts_AndTheCommentLinksToTheRun()
    {
        using var scenario = CiScenario(_low);
        scenario.PullRequestBuild("feat/scan", "release-1.1.0", 7).Expecting("DockerImageChecks");

        // the link a build is given is to its job, and a run's artifacts are listed on the page of the run
        scenario.Fixture.Environment.Ci = ((Nuke.Playbook.Context.GitHubCiHost)scenario.Fixture.Environment.Ci!) with { RunLink = "https://github.com/acme/lib/actions/runs/200/job/777" };
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.FileSystem.Directory.EnumerateFiles(scenario.Fixture.Root, "*.fake-scanner.json", System.IO.SearchOption.AllDirectories).Should().ContainSingle(f => f.Contains("scans", System.StringComparison.Ordinal));
        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().Contain("[artifacts of the run](https://github.com/acme/lib/actions/runs/200#artifacts)");
    }

    // the candidate records how many there are of each severity, and where the list is, in the tag the versioning pull request reads, and that pull request shows them
    [Fact]
    public void TheVersioningPullRequest_ShowsWhatTheReleaseCandidateFound_FromTheTag()
    {
        using var scenario = CiScenario(_high, _low);

        var candidate = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerImageChecks", "CoreWorkflowTasks"));
        candidate.ExitCode.Should().Be(0, candidate.Log);
        var tag = scenario.Fixture.Git.GetTagMessage("1.1.0-components");
        tag.Should().Contain("ImageScans").And.Contain("SeverityCounts").And.NotContain("CVE-2026-3", "the tag has the counts, not the list");
        scenario.Fixture.Github.CheckRuns.Should().ContainSingle().Which.Commit.Should().NotBe(scenario.Fixture.Github.PullRequestHeadCommit, "a candidate is a push: its check is on its own commit");

        scenario.Scanners.Clear();
        var versioning = this.Run(scenario.PullRequestBuild("release-1.1.0", "main", 8).Expecting("CoreWorkflowTasks"));

        versioning.ExitCode.Should().Be(0, versioning.Log);
        versioning.StatusOf("DockerImageChecks").Should().NotBe("Succeeded", "the versioning pull request scans nothing: it shows what the candidate found");
        scenario.Fixture.Github.CheckRuns.Should().ContainSingle("the versioning pull request makes no check of its own");
        var comment = scenario.Fixture.Github.UpsertCommentCalls.Last().Body;
        comment.Should().Contain("Image Scanning").And.Contain("🟧 1 High · 🟦 1 Low").And.Contain("[list](https://github.com/acme/lib/runs/1)");
    }

    [Fact]
    public void ABuildWithNoScanner_HasNoScan()
    {
        using var scenario = new PackageScenario(fixture: "PackageKinds/Executable");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages", "DockerPublishImages"));

        result.ExitCode.Should().Be(0, result.Log);
        result.StatusOf("DockerImageChecks").Should().Be("Skipped");
    }

    [Fact]
    public void ALocalBuild_DoesNotScan_WithoutLocalDockerScan()
    {
        using var scenario = LocalScenario(localDockerScan: false);

        var result = this.Run(scenario.Expecting("DockerBuildAppImages"));

        result.ExitCode.Should().Be(0, result.Log);
        result.StatusOf("DockerImageChecks").Should().Be("Skipped");
        scenario.Scanners.Single().Scanned.Should().BeEmpty();
    }

    [Fact]
    public void ALocalBuild_WithLocalDockerScan_Scans()
    {
        using var scenario = LocalScenario(localDockerScan: true);

        var result = this.Run(scenario.Expecting("DockerBuildAppImages", "DockerImageChecks"));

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
        scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerBuildAppImages").ExpectingFailure("DockerImageChecks");

        scenario.Fixture.Output = this._output;
        var result = scenario.Run<GrypeBuild>(configure: (container, _) => container.RegisterInstance<IGrypeCli>(grype));
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        grype.Scanned.Should().ContainSingle();
        result.Log.Should().Contain("Grype found 2 vulnerabilities").And.Contain("1 in ").And.Contain("(Grype)").And.Contain("CVE-2026-9");
        scenario.Docker.PushedLoaded.Should().BeEmpty();
    }
}
