using System;
using System.Linq;
using System.Net;
using AwesomeAssertions;
using Nuke.Playbook.Cli;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.TestHelpers.Fakes;
using Octokit;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// A repository with one library, taken through its release cycle one simulated build at a time.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class ReleaseCycleEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public ReleaseCycleEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    // every simulated build's log goes to the test output, so a run can be read even when it passes
    private E2EResult Run(PackageScenario scenario, PlaybookTarget? entry = null)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public void FeatureBranch_BuildsAMinorPrereleaseOfTheChangedLibrary()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/widget", scenario.Fixture.Root);
        scenario.Fixture.Environment.KeepFilesOnDisk = true;

        scenario.Expecting("DotNetNugetPack", "DotNetNugetPush");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("src/Lib @ 1.0.0 => 1.1.0-widget");
    }

    [Fact]
    public void MinorRelease_FromReleaseCandidateThroughVersioningPullRequestToRelease()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        // 1. a push to the release branch builds a release candidate and records the component versions
        var candidate = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks"));
        candidate.ExitCode.Should().Be(0, candidate.Log);
        candidate.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.1\.0-rc\.\d+");
        scenario.Fixture.Git.TagCalls.Select(t => t.Name).Should().Equal("1.1.0-components");

        // 2. the versioning pull request (release branch into main) marks the version about to be released
        var versioningPr = this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks"));
        versioningPr.ExitCode.Should().Be(0, versioningPr.Log);
        scenario.Fixture.Git.TagCalls.Select(t => t.Name).Should().Contain("vnext-1.1.0");

        // 3. merging it runs the promote workflow on main, which releases that version
        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);
        release.ExitCode.Should().Be(0, release.Log);

        var git = scenario.Fixture.Git;
        git.GetTagsMergedInto("main").Should().Contain("1.1.0");
        git.GetTagRefs("vnext-*").Should().BeEmpty("the vnext tag is removed once it has been released");
        git.GetTagRefs("1.1.0-components").Should().BeEmpty();
        git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0"], "the next release branch replaces the one just released");
        scenario.Fixture.Github.CreateReleaseCalls.Should().ContainSingle().Which.Tag.Should().Be("1.1.0");
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().Equal("release-1.2.0");
    }

    [Fact]
    public void ThePromoteWorkflow_DownloadsTheReleaseCandidateFromTheFeedAndPushesItBackAtTheReleaseVersion()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture
            .WithParameter("NugetFeed", "https://nuget.example/v3")
            .WithParameter("NugetToken", "FEED-TOKEN");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        scenario.NugetPush.Pushes.Clear();

        var release = this.Run(
            scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks").ExpectingWork("nuget feed: download Lib", "git: tag 1.1.0", "github: create release 1.1.0"),
            PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        scenario.NugetPackages.Downloaded.Should().ContainSingle().Which.Should().MatchRegex(@"^Lib\.1\.1\.0-rc\.\d+$");
        var (packages, feed, token) = scenario.NugetPush.Pushes.Should().ContainSingle().Which;
        feed.Should().Be("https://nuget.example/v3");
        token.Should().Be("FEED-TOKEN");
        packages.Select(p => p.Name).Should().Equal("Lib.1.1.0.nupkg");
    }

    [Fact]
    public void ReleaseMajor_CutsTheNextMajorBranch()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        scenario.Expecting("CutMajorBranch", "ReleaseMajor");
        var result = this.Run(scenario.ReleaseMajorWorkflow(), PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-2.0.0"], "the new major branch replaces the old release branch");
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().Equal("release-2.0.0");
        scenario.Fixture.Github.RetargetCalls.Should().Equal([("release-1.1.0", "release-2.0.0")]);
        // only the version bump is worked out - the repository is not built
        result.Log.Should().NotContain("Build Item Version");
        result.Log.Should().Contain("Hooray it passed!!").And.NotContain("never set an output", "the workflow ends with the banner like every other");
    }

    [Fact]
    public void ReleaseHotFix_CutsAPatchBranchFromMain()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");

        scenario.Expecting("CutHotFixBranch", "ReleaseHotFix");
        var result = this.Run(scenario.ReleaseHotFixWorkflow(), PlaybookTarget.ReleaseHotFix);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-1.1.1"]);
        scenario.Fixture.Git.PushCalls.Should().ContainSingle().Which.RefSpec.Should().Be("origin/main:refs/heads/release-1.1.1");
        result.Log.Should().Contain("Hooray it passed!!").And.NotContain("never set an output", "the workflow ends with the banner like every other");
    }

    [Fact]
    public void MajorRelease_ThroughTheSameCycleLandsOnTheNextMajorVersion()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.4.0");
        // as left by the ReleaseMajor workflow
        scenario.Fixture.Git.RemoteBranches = ["release-2.0.0"];

        var candidate = this.Run(scenario.PushBuild("release-2.0.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks"));
        candidate.ExitCode.Should().Be(0, candidate.Log);
        candidate.Log.Should().MatchRegex(@"src/Lib @ 1\.4\.0 => 2\.0\.0-rc\.\d+");

        var versioningPr = this.Run(scenario.PullRequestBuild("release-2.0.0", "main", number: 8).Expecting("CoreWorkflowTasks"));
        versioningPr.ExitCode.Should().Be(0, versioningPr.Log);

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);
        release.ExitCode.Should().Be(0, release.Log);
        release.Log.Should().Contain("Calculated Build Version: 2.0.0 for type Release");

        var git = scenario.Fixture.Git;
        git.GetTagsMergedInto("main").Should().Contain("2.0.0");
        git.GetTagRefs("vnext-*").Should().BeEmpty();
        scenario.Fixture.Github.CreateReleaseCalls.Should().ContainSingle().Which.Tag.Should().Be("2.0.0");
    }

    [Fact]
    public void HotFix_ThroughTheSameCycleLandsOnTheNextPatchVersion()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");
        // as left by the ReleaseHotFix workflow
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.1"];

        var candidate = this.Run(scenario.PushBuild("release-1.1.1", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks"));
        candidate.ExitCode.Should().Be(0, candidate.Log);
        candidate.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.1\.1-rc\.\d+|src/Lib @ 1\.1\.0 => 1\.1\.1-rc\.\d+");

        var versioningPr = this.Run(scenario.PullRequestBuild("release-1.1.1", "main", number: 9).Expecting("CoreWorkflowTasks"));
        versioningPr.ExitCode.Should().Be(0, versioningPr.Log);

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);
        release.ExitCode.Should().Be(0, release.Log);
        release.Log.Should().Contain("Calculated Build Version: 1.1.1 for type Release");
        scenario.Fixture.Git.GetTagsMergedInto("main").Should().Contain("1.1.1");
    }

    [Fact]
    public void VersioningPullRequest_WhileAHotFixBranchIsOpen_IsBlocked()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        this.Run(scenario.PushBuild("release-1.2.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);

        var versioningPr = this.Run(scenario.PullRequestBuild("release-1.2.0", "main", number: 10).ExpectingFailure("CoreBoot"));

        versioningPr.ExitCode.Should().NotBe(0);
        versioningPr.Log.Should().Contain("Cannot merge this release while hotfix branch release-1.1.1 is still open");
    }

    [Fact]
    public void HotFixRelease_WhenThePrimaryReleaseBranchIsAlreadyOpenAndDefault_OnlyRemovesTheHotFixBranch()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        scenario.Fixture.Github.DefaultBranch = "release-1.2.0";
        this.Run(scenario.PushBuild("release-1.1.1", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.1", "main", number: 9).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0"]);
        scenario.Fixture.Git.PushCalls.Should().NotContain(p => p.RefSpec.StartsWith("HEAD:", StringComparison.Ordinal), "the next release branch already exists");
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty("it is already the default branch");
        scenario.Fixture.Github.CreateReleaseCalls.Should().ContainSingle().Which.Tag.Should().Be("1.1.1");
    }

    [Fact]
    public void MinorRelease_RetargetsTheOpenPullRequestsAndTellsThemToMergeTheNewBranch()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.Github.OpenPullRequests["release-1.1.0"] = [11, 12];
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        scenario.Fixture.Github.UpsertCommentCalls.Should().NotContain(c => c.PrNumber == 11 || c.PrNumber == 12, "the builds so far were for other pull requests");

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        var github = scenario.Fixture.Github;
        github.RetargetCalls.Should().Equal([("release-1.1.0", "release-1.2.0")]);
        github.OpenPullRequests.Should().ContainKey("release-1.2.0").WhoseValue.Should().Equal(11, 12);
        foreach (var number in new[] { 11, 12 })
        {
            var body = github.UpsertCommentCalls.Should().ContainSingle(c => c.PrNumber == number).Which.Body;
            body.Should().Contain("release-1.1.0").And.Contain("git merge origin/release-1.2.0").And.NotContain("{{", "every placeholder is filled in");
        }

        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0"]);
        github.MergeCalls.Should().BeEmpty("only a hotfix is merged into the release under development");
    }

    [Fact]
    public void MajorRelease_RetargetsTheOpenPullRequestsAndTellsThemToMergeTheNewBranch()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.Github.OpenPullRequests["release-1.1.0"] = [31];

        var result = this.Run(scenario.ReleaseMajorWorkflow(), PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().Be(0, result.Log);
        var github = scenario.Fixture.Github;
        github.RetargetCalls.Should().Equal([("release-1.1.0", "release-2.0.0")]);
        var body = github.UpsertCommentCalls.Should().ContainSingle(c => c.PrNumber == 31).Which.Body;
        body.Should().Contain("release-1.1.0").And.Contain("git merge origin/release-2.0.0").And.NotContain("{{");
    }

    [Fact]
    public void HotFixRelease_LeavesTheOpenPullRequestsOfTheReleaseUnderDevelopmentAlone()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        scenario.Fixture.Github.DefaultBranch = "release-1.2.0";
        scenario.Fixture.Github.OpenPullRequests["release-1.2.0"] = [21];
        scenario.Fixture.Github.OpenPullRequests["release-1.1.1"] = [22];
        this.Run(scenario.PushBuild("release-1.1.1", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.1", "main", number: 9).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        scenario.Fixture.Github.RetargetCalls.Should().BeEmpty("a hotfix does not replace the release under development, and nothing moves onto it");
        scenario.Fixture.Github.UpsertCommentCalls.Should().NotContain(c => c.PrNumber == 21 || c.PrNumber == 22);
    }

    // a hotfix 1.1.1 released while release-1.2.0 is under development, as it stands when the promote workflow runs on main
    private PackageScenario HotFixReadyToPromote()
    {
        var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        scenario.Fixture.Github.DefaultBranch = "release-1.2.0";
        this.Run(scenario.PushBuild("release-1.1.1", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.1", "main", number: 9).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        return scenario;
    }

    [Fact]
    public void HotFixRelease_IsMergedIntoTheOpenReleaseBranchByTheBot()
    {
        using var scenario = this.HotFixReadyToPromote();

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        var github = scenario.Fixture.Github;
        github.MergeCalls.Should().Equal([("release-1.2.0", "main", "Automated: sync hotfix 1.1.1 to current release", "repo-token")]);
        github.CreatePullRequestCalls.Should().BeEmpty("it merged cleanly");
        github.CreateBranchCalls.Should().BeEmpty();
    }

    [Fact]
    public void HotFixRelease_ThatConflicts_OpensAPullRequestFromABranchOfMainAndApprovesItAsActions()
    {
        using var scenario = this.HotFixReadyToPromote();
        scenario.Fixture.Github.MergeResult = MergeOutcome.Conflict;

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        var github = scenario.Fixture.Github;
        github.CreateBranchCalls.Should().Equal([("hotfix-merge/1.1.1-into-release-1.2.0", "main", "repo-token")]);
        var pullRequest = github.CreatePullRequestCalls.Should().ContainSingle().Which;
        pullRequest.Title.Should().Be("Automated: sync hotfix 1.1.1 to current release", "the title of the pull request is what its history shows");
        pullRequest.Head.Should().Be("hotfix-merge/1.1.1-into-release-1.2.0");
        pullRequest.Base.Should().Be("release-1.2.0");
        pullRequest.Token.Should().Be("repo-token", "a pull request opened with the build's own token would not start the checks it needs to merge");
        pullRequest.Body.Should().Contain("merge commit").And.Contain("conflict").And.Contain("git merge --no-ff origin/hotfix-merge/1.1.1-into-release-1.2.0").And.Contain("git push origin release-1.2.0").And.Contain("bypass");
        github.ApproveCalls.Should().Equal([(pullRequest.Number, "ci-token")]);
    }

    [Fact]
    public void HotFixRelease_WhenActionsMayNotApprove_StillSucceedsAndLeavesTheApprovalToAPerson()
    {
        using var scenario = this.HotFixReadyToPromote();
        scenario.Fixture.Github.MergeResult = MergeOutcome.Conflict;
        scenario.Fixture.Github.ApproveFailure = new ApiException("GitHub Actions is not permitted to approve pull requests", HttpStatusCode.Forbidden);

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        scenario.Fixture.Github.CreatePullRequestCalls.Should().ContainSingle();
        release.Log.Should().Contain("Could not approve pull request");
    }

    [Fact]
    public void HotFixRelease_ThatTheOpenReleaseAlreadyHas_OpensNothing()
    {
        using var scenario = this.HotFixReadyToPromote();
        scenario.Fixture.Github.MergeResult = MergeOutcome.AlreadyUpToDate;

        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        scenario.Fixture.Github.CreatePullRequestCalls.Should().BeEmpty();
        scenario.Fixture.Github.CreateBranchCalls.Should().BeEmpty();
    }

    [Fact]
    public void ReleaseHotFix_DoesNotNeedTheSettingsOfThePluginsTheBuildLists()
    {
        // OctopusBuild lists the Octopus plugin, which needs a url and a token in CI; a hotfix is cut from a build that has neither
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Github.DefaultBranch = "main";

        scenario.Expecting("CutHotFixBranch", "ReleaseHotFix");
        var result = scenario.ReleaseHotFixWorkflow().Run<OctopusBuild>(PlaybookTarget.ReleaseHotFix);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Git.PushCalls.Should().ContainSingle().Which.RefSpec.Should().Be("origin/main:refs/heads/release-1.1.1");
    }

    [Fact]
    public void ReleaseMajor_DoesNotNeedTheSettingsOfThePluginsTheBuildLists()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        scenario.Expecting("CutMajorBranch", "ReleaseMajor");
        var result = scenario.ReleaseMajorWorkflow().Run<OctopusBuild>(PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-2.0.0"]);
    }

    [Fact]
    public void AnOrdinaryBuild_StillNeedsTheSettingsOfThePluginsTheBuildLists()
    {
        using var scenario = new PackageScenario();

        scenario.ExpectingFailure("CoreBoot");
        var result = scenario.PushBuild("main").Run<OctopusBuild>();

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Octopus Token is required when running in CI");
    }
}
