using System;
using System.Linq;
using AwesomeAssertions;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// What a release that fails part of the way leaves behind. The release workflow is a sequence of changes to git and GitHub that cannot be undone as a
// whole: these tests state where each failure stops it, and so what state a person finds the repository in. They describe how it works today; where a
// test says a run cannot be repeated, that is the thing to change if the flow is made re-runnable.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class ReleaseFailureEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public ReleaseFailureEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private E2EResult Run(PackageScenario scenario, PlaybookTarget? entry = null)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        return result;
    }

    // release 1.1.0 as it stands when the promote workflow is about to run: the candidate and the versioning pull request have been built
    private PackageScenario ReadyToPromote()
    {
        var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPush")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        return scenario;
    }

    [Fact]
    public void VersioningPullRequest_BuiltBeforeTheCandidateHasRecordedItsComponents_FailsAndRecordsNothingToRelease()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        var result = this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).ExpectingFailure("CoreBoot"));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("The release candidate has not recorded what it built").And.Contain("1.1.0-components").And.Contain("release-1.1.0");
        scenario.Fixture.Git.GetTagRefs("vnext-*").Should().BeEmpty("a release must not be set up from nothing: the next build would promote nothing and succeed");
    }

    [Fact]
    public void Promote_WhenTheVersioningPullRequestRecordedNoComponents_FailsInsteadOfPromotingNothing()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        scenario.Fixture.Git.SeedTag("vnext-1.1.0", PackageScenario.ComponentVersions("1.1.0", []));

        var result = this.Run(scenario.PushBuild("main", runId: 103).ExpectingFailure("CoreBoot"), PlaybookTarget.Promote);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("The versioning pull request has not recorded what to release").And.Contain("vnext-1.1.0");
        var git = scenario.Fixture.Git;
        git.GetTagsMergedInto("main").Should().NotContain("1.1.0", "nothing is tagged as released");
        scenario.Fixture.Github.CreateReleaseCalls.Should().BeEmpty();
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty();
    }

    [Fact]
    public void VersioningPullRequest_WhenAHotfixWasReleasedAfterTheReleaseWasCut_FailsAndSaysToMergeTheBaseBranchIn()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPush")).ExitCode.Should().Be(0);
        scenario.Fixture.Git.AncestorResult = false;

        var result = this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).ExpectingFailure("CoreBoot"));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("release-1.1.0 does not have everything that is on main").And.Contain("Merge main into release-1.1.0");
        scenario.Fixture.Git.GetTagRefs("vnext-*").Should().BeEmpty("a release must not be set up from a branch that is missing a hotfix");
    }

    [Fact]
    public void VersioningPullRequest_WhenGitCannotSayWhetherTheReleaseHasTheBaseBranch_FailsRatherThanGoingAheadUnchecked()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPush")).ExitCode.Should().Be(0);
        scenario.Fixture.Git.AncestorResult = null;

        var result = this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).ExpectingFailure("CoreBoot"));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Git could not compare release-1.1.0 with main").And.Contain("fetched in full");
        scenario.Fixture.Git.GetTagRefs("vnext-*").Should().BeEmpty("a release is not set up when it cannot be checked");
    }

    private static bool IsTheNextReleaseBranch(string refSpec) => refSpec.EndsWith("refs/heads/release-1.2.0", StringComparison.Ordinal);

    [Fact]
    public void Promote_WhenTheNextReleaseBranchIsRejected_FailsWithTheReleaseTaggedAndPublishedButNotFinished()
    {
        using var scenario = this.ReadyToPromote();
        scenario.Fixture.Git.RejectPush = IsTheNextReleaseBranch;

        var result = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote").ExpectingFailure("CoreWorkflowTasks").ExpectingWork("git: tag 1.1.0"), PlaybookTarget.Promote);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Oh no, that didn't work!!");
        var git = scenario.Fixture.Git;
        var github = scenario.Fixture.Github;
        git.GetTagsMergedInto("main").Should().Contain("1.1.0", "the tag is pushed before the branches are touched");
        git.GetTagRefs("1.1.0-components").Should().BeEmpty("the candidate record is cleared with the tag");
        github.CreateReleaseCalls.Select(c => c.Tag).Should().Equal("1.1.0");
        git.RemoteBranches.Should().BeEquivalentTo(["release-1.1.0"], "the next branch was refused, and the merged one is only deleted at the end");
        github.SetDefaultBranchCalls.Should().BeEmpty();
        git.GetTagRefs("vnext-*").Should().NotBeEmpty("the marker of the version about to be released is removed last, so it is still there");
    }

    [Fact]
    public void Promote_WhenTheGitHubReleaseCannotBeCreated_FailsAfterTheTagIsPushedAndBeforeAnyBranchIsTouched()
    {
        using var scenario = this.ReadyToPromote();
        scenario.Fixture.Github.CreateReleaseFailure = new InvalidOperationException("GitHub is unavailable");

        var result = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote").ExpectingFailure("CoreWorkflowTasks").ExpectingWork("git: tag 1.1.0"), PlaybookTarget.Promote);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Oh no, that didn't work!!");
        var git = scenario.Fixture.Git;
        git.GetTagsMergedInto("main").Should().Contain("1.1.0");
        scenario.Fixture.Github.CreateReleaseCalls.Should().BeEmpty();
        git.RemoteBranches.Should().BeEquivalentTo(["release-1.1.0"]);
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty();
        git.GetTagRefs("vnext-*").Should().NotBeEmpty();
    }

    [Fact]
    public void Promote_RunAgainAfterTheReleaseWasPublished_IsAnOrdinaryBuild_AndTheNextBranchIsNeverCut()
    {
        using var scenario = this.ReadyToPromote();
        scenario.Fixture.Git.RejectPush = IsTheNextReleaseBranch;
        this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote").ExpectingFailure("CoreWorkflowTasks").ExpectingWork("git: tag 1.1.0", "github: create release 1.1.0"), PlaybookTarget.Promote).ExitCode.Should().NotBe(0);
        scenario.Fixture.Git.RejectPush = null;

        // the cause is gone (the branch would now be accepted), but the release is already tagged, so the run is no longer a promotion: it is an
        // ordinary build, that succeeds and leaves the release unfinished - see "Known limitations" in docs/release-flow.md
        var again = this.Run(scenario.PushBuild("main", runId: 104).Expecting("Promote"), PlaybookTarget.Promote);

        again.ExitCode.Should().Be(0);
        again.BuildType.Should().NotBe("Release");
        scenario.Fixture.Github.CreateReleaseCalls.Should().ContainSingle("the second run made no second release");
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-1.1.0"], "the next branch is still not cut");
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty();
    }

    [Fact]
    public void ReleaseHotFix_WhenTheBranchPushIsRejected_FailsAndSaysSo()
    {
        using var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Git.RejectPush = refSpec => refSpec.EndsWith("refs/heads/release-1.1.1", StringComparison.Ordinal);

        scenario.Expecting("ReleaseHotFix").ExpectingFailure("CutHotFixBranch");
        var result = this.Run(scenario.ReleaseHotFixWorkflow(), PlaybookTarget.ReleaseHotFix);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Oh no, that didn't work!!").And.NotContain("never set an output");
        scenario.Fixture.Git.RemoteBranches.Should().NotContain("release-1.1.1");
    }

    [Fact]
    public void ReleaseMajor_WhenTheBranchPushIsRejected_FailsAndChangesNothingElse()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.Git.RejectPush = refSpec => refSpec.EndsWith("refs/heads/release-2.0.0", StringComparison.Ordinal);

        scenario.Expecting("ReleaseMajor").ExpectingFailure("CutMajorBranch");
        var result = this.Run(scenario.ReleaseMajorWorkflow(), PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Oh no, that didn't work!!").And.NotContain("never set an output");
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-1.1.0"]);
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty("the default branch is only handed over once the new branch exists");
        scenario.Fixture.Github.RetargetCalls.Should().BeEmpty();
    }

    // a major release is cut from the open release branch, as it stands on main with a hotfix possibly released or open
    private static PackageScenario MajorReadyToCut(params string[] remoteBranches)
    {
        var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = remoteBranches;
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        return scenario;
    }

    private static void AssertNothingWasCut(PackageScenario scenario, params string[] branchesLeft)
    {
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(branchesLeft);
        scenario.Fixture.Git.PushCalls.Should().BeEmpty();
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty();
        scenario.Fixture.Github.RetargetCalls.Should().BeEmpty();
    }

    [Fact]
    public void ReleaseMajor_WithAHotfixOpen_FailsAndNamesTheHotfixBeforeCuttingAnything()
    {
        using var scenario = MajorReadyToCut("release-1.1.0", "release-1.0.1");

        scenario.Expecting("ReleaseMajor").ExpectingFailure("CutMajorBranch");
        var result = this.Run(scenario.ReleaseMajorWorkflow(), PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("A hotfix is open (release-1.0.1)").And.Contain("Finish and release it");
        AssertNothingWasCut(scenario, "release-1.1.0", "release-1.0.1");
    }

    [Fact]
    public void ReleaseMajor_WhenTheReleaseBranchLacksAReleasedHotfix_FailsAndAsksForMainToBeMergedIn()
    {
        using var scenario = MajorReadyToCut("release-1.1.0");
        scenario.Fixture.Git.AncestorResult = false;

        scenario.Expecting("ReleaseMajor").ExpectingFailure("CutMajorBranch");
        var result = this.Run(scenario.ReleaseMajorWorkflow(), PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("release-1.1.0 does not have everything that is on main").And.Contain("Merge main into release-1.1.0").And.Contain("run the major release again");
        AssertNothingWasCut(scenario, "release-1.1.0");
    }

    [Fact]
    public void ReleaseMajor_WhenGitCannotSayWhetherTheReleaseBranchHasMain_FailsRatherThanCuttingUnchecked()
    {
        using var scenario = MajorReadyToCut("release-1.1.0");
        scenario.Fixture.Git.AncestorResult = null;

        scenario.Expecting("ReleaseMajor").ExpectingFailure("CutMajorBranch");
        var result = this.Run(scenario.ReleaseMajorWorkflow(), PlaybookTarget.ReleaseMajor);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Git could not compare release-1.1.0 with main");
        AssertNothingWasCut(scenario, "release-1.1.0");
    }
}
