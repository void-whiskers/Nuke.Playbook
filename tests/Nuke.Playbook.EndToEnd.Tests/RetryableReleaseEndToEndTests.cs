using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using AwesomeAssertions;
using Nuke.Playbook.Cli;
using Nuke.Playbook.EndToEnd.Harness;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// A release that fails part of the way is finished by running it again. For each step of the release, one run has that step fail once, a second run is made,
// and what the repository looks like at the end is compared with a release that never failed.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class RetryableReleaseEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public RetryableReleaseEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    // every step of releasing 1.1.0 that changes git or GitHub, by the name the fakes give it
    public static TheoryData<string> Steps => new()
    {
        "git tag component-versions",
        "git push component-versions",
        "git tag 1.1.0",
        "git push 1.1.0",
        "git delete 1.1.0-components",
        "github create release 1.1.0",
        "git push HEAD:refs/heads/release-1.2.0",
        "github set default release-1.2.0",
        "github retarget release-1.1.0",
        "github comment 12",
        "git delete release-1.1.0",
        "github publish release 1.1.0",
        "git delete vnext-1.1.0",
    };

    [Fact]
    public void ARelease_WithNothingFailing_FinishesTheWholeRelease()
    {
        using var scenario = this.ReadyToPromote();

        this.Promote(scenario, runId: 103).ExitCode.Should().Be(0);

        var state = Snapshot(scenario);
        state.Tags.Should().Contain(["1.1.0", "component-versions"]).And.NotContain(["1.1.0-components", "vnext-1.1.0"]);
        state.Branches.Should().BeEquivalentTo(["release-1.2.0"]);
        state.DefaultBranch.Should().Be("release-1.2.0");
        state.PublishedReleases.Should().Equal("1.1.0");
    }

    [Theory]
    [MemberData(nameof(Steps))]
    public void ARelease_ThatFailsAtAStep_IsFinishedByRunningItAgain_AndEndsAsOneThatNeverFailed(string step)
    {
        using var uninterrupted = this.ReadyToPromote();
        this.Promote(uninterrupted, runId: 103).ExitCode.Should().Be(0);

        using var scenario = this.ReadyToPromote();
        scenario.Fixture.Git.Faults.FailOnce(step);
        scenario.Fixture.Github.Faults.FailOnce(step);
        var failed = this.Promote(scenario, runId: 103, expectingFailure: true);
        failed.ExitCode.Should().NotBe(0, $"{step} was made to fail");
        (scenario.Fixture.Git.Faults.Tripped.Count + scenario.Fixture.Github.Faults.Tripped.Count).Should().Be(1, "the step is one the release makes");

        var again = this.Promote(scenario, runId: 104);

        again.ExitCode.Should().Be(0, again.Log);
        Snapshot(scenario).Should().BeEquivalentTo(Snapshot(uninterrupted));
    }


    [Theory]
    [InlineData("git push 1.1.0")]
    [InlineData("github create release 1.1.0")]
    [InlineData("github set default release-1.2.0")]
    [InlineData("github publish release 1.1.0")]
    public void ARelease_ThatMeetsATransientFailure_RetriesTheStepAndFinishesInTheSameRun(string step)
    {
        using var uninterrupted = this.ReadyToPromote();
        this.Promote(uninterrupted, runId: 103).ExitCode.Should().Be(0);

        using var scenario = this.ReadyToPromote();
        var unavailable = new HttpRequestException("503 Service Unavailable");
        scenario.Fixture.Git.Faults.FailOnce(step, unavailable);
        scenario.Fixture.Github.Faults.FailOnce(step, unavailable);

        var result = this.Promote(scenario, runId: 103);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("may work again").And.Contain("trying again in 2s");
        (scenario.Fixture.Git.Faults.Tripped.Count + scenario.Fixture.Github.Faults.Tripped.Count).Should().Be(1);
        Snapshot(scenario).Should().BeEquivalentTo(Snapshot(uninterrupted));
    }
    [Fact]
    public void ARelease_WhoseTagIsOnAnotherCommit_FailsAndMovesNothing()
    {
        using var scenario = this.ReadyToPromote();
        scenario.Fixture.Git.SeedTag("1.1.0", "someone else's", target: "ffffffffffffffffffffffffffffffffffffffff");

        var result = this.Promote(scenario, runId: 103, expectingFailure: true);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("A tag is never moved");
        scenario.Fixture.Git.GetRemoteTagTarget("1.1.0").Should().Be("ffffffffffffffffffffffffffffffffffffffff");
        scenario.Fixture.Github.PublishedReleases.Should().BeEmpty();
    }

    public static TheoryData<string> HotfixSteps => new()
    {
        "git tag 1.1.1",
        "git push 1.1.1",
        "git delete 1.1.1-components",
        "github create release 1.1.1",
        "github merge main into release-1.2.0",
        "github create branch hotfix-merge/1.1.1-into-release-1.2.0",
        "github open pull request hotfix-merge/1.1.1-into-release-1.2.0",
        "github approve 900",
        "github publish release 1.1.1",
        "git delete release-1.1.1",
        "git delete vnext-1.1.1",
    };

    public static TheoryData<string> MajorSteps => new()
    {
        "git push origin/release-1.5.0:refs/heads/release-2.0.0",
        "github set default release-2.0.0",
        "github retarget release-1.5.0",
        "github comment 12",
        "git delete release-1.5.0",
    };

    // the release is a hotfix whose merge into the release under development conflicts, so a pull request has to be opened
    [Theory]
    [MemberData(nameof(HotfixSteps))]
    public void AHotfix_ThatFailsAtAStep_IsFinishedByRunningItAgain_AndEndsAsOneThatNeverFailed(string step)
    {
        using var uninterrupted = this.HotfixReadyToPromote();
        this.Promote(uninterrupted, runId: 103).ExitCode.Should().Be(0);

        using var scenario = this.HotfixReadyToPromote();
        scenario.Fixture.Git.Faults.FailOnce(step);
        scenario.Fixture.Github.Faults.FailOnce(step);
        this.Promote(scenario, runId: 103, expectingFailure: true).ExitCode.Should().NotBe(0, $"{step} was made to fail");
        (scenario.Fixture.Git.Faults.Tripped.Count + scenario.Fixture.Github.Faults.Tripped.Count).Should().Be(1, "the step is one the release makes");

        var again = this.Promote(scenario, runId: 104);

        again.ExitCode.Should().Be(0, again.Log);
        Snapshot(scenario).Should().BeEquivalentTo(Snapshot(uninterrupted));
        scenario.Fixture.Github.CreatePullRequestCalls.Should().ContainSingle("the conflict is one pull request however many runs it took");
    }

    [Theory]
    [MemberData(nameof(MajorSteps))]
    public void AMajorRelease_ThatFailsAtAStep_IsFinishedByRunningItAgain_AndEndsAsOneThatNeverFailed(string step)
    {
        using var uninterrupted = MajorReadyToCut();
        this.Cut(uninterrupted, expectingFailure: false).ExitCode.Should().Be(0);

        using var scenario = MajorReadyToCut();
        scenario.Fixture.Git.Faults.FailOnce(step);
        scenario.Fixture.Github.Faults.FailOnce(step);
        this.Cut(scenario, expectingFailure: true).ExitCode.Should().NotBe(0, $"{step} was made to fail");
        (scenario.Fixture.Git.Faults.Tripped.Count + scenario.Fixture.Github.Faults.Tripped.Count).Should().Be(1, "the step is one the major cut makes");

        var again = this.Cut(scenario, expectingFailure: false);

        again.ExitCode.Should().Be(0, again.Log);
        Snapshot(scenario).Should().BeEquivalentTo(Snapshot(uninterrupted));
        scenario.Fixture.Github.RetargetCalls.Should().NotBeEmpty();
    }

    private PackageScenario HotfixReadyToPromote()
    {
        var scenario = new PackageScenario(releasedVersion: "1.1.0");
        scenario.Fixture.Git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        scenario.Fixture.Github.DefaultBranch = "release-1.2.0";
        scenario.Fixture.Github.MergeResult = MergeOutcome.Conflict;
        this.Run(scenario.PushBuild("release-1.1.1", runId: 101).Expecting("DotNetNugetPush")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.1", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        return scenario;
    }

    private static PackageScenario MajorReadyToCut()
    {
        var scenario = new PackageScenario(releasedVersion: "1.4.0");
        scenario.Fixture.Git.RemoteBranches = ["release-1.5.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.5.0";
        scenario.Fixture.Github.OpenPullRequests["release-1.5.0"] = [12];
        return scenario;
    }

    private E2EResult Cut(PackageScenario scenario, bool expectingFailure)
    {
        var build = scenario.ReleaseMajorWorkflow();
        build = expectingFailure ? build.Expecting("ReleaseMajor").ExpectingFailure("CutMajorBranch") : build.Expecting("CutMajorBranch", "ReleaseMajor");
        return this.Run(build, PlaybookTarget.ReleaseMajor);
    }

    private PackageScenario ReadyToPromote()
    {
        var scenario = new PackageScenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.Github.OpenPullRequests["release-1.1.0"] = [12];
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPush")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        return scenario;
    }

    private E2EResult Promote(PackageScenario scenario, int runId, bool expectingFailure = false)
    {
        var build = scenario.PushBuild("main", runId: runId);
        build = expectingFailure ? build.Expecting("DotNetPromote").ExpectingFailure("CoreWorkflowTasks") : build.Expecting("Promote");
        return this.Run(build, PlaybookTarget.Promote);
    }

    private E2EResult Run(PackageScenario scenario, PlaybookTarget? entry = null)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        return result;
    }

    private static RepositoryState Snapshot(PackageScenario scenario) => new(
        [.. scenario.Fixture.Git.GetTagRefs("*").Select(t => t.Replace("refs/tags/", string.Empty, StringComparison.Ordinal)).Order(StringComparer.Ordinal)],
        [.. scenario.Fixture.Git.RemoteBranches.Order(StringComparer.Ordinal)],
        scenario.Fixture.Github.DefaultBranch,
        [.. scenario.Fixture.Github.PublishedReleases.Order(StringComparer.Ordinal)],
        [.. scenario.Fixture.Github.CreateReleaseCalls.Select(c => c.Tag).Order(StringComparer.Ordinal)],
        [.. scenario.Fixture.Github.OpenPullRequests.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}: {string.Join(',', p.Value)}")],
        [.. scenario.Fixture.Github.CreatePullRequestCalls.Select(c => $"{c.Head} into {c.Base}")]);

    private sealed record RepositoryState(
        IReadOnlyList<string> Tags,
        IReadOnlyList<string> Branches,
        string DefaultBranch,
        IReadOnlyList<string> PublishedReleases,
        IReadOnlyList<string> Releases,
        IReadOnlyList<string> OpenPullRequests,
        IReadOnlyList<string> PullRequestsOpened);
}
