using System;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// One repository with one component, taken through each kind of release as a continuous process: every build in a test runs against
// the git and GitHub state the builds before it left behind, exactly as the real workflows do.
//
//   a minor release: a pull request, the release candidate, the versioning pull request, the release       -> tag 1.1.0
//   a hotfix: the workflow that cuts the hotfix branch, then the same four stages                             -> tag 1.1.1
//   a major release: the workflow that cuts the major branch, then the same four stages                       -> tag 2.0.0
//
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class ReleaseLifecycleEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public ReleaseLifecycleEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    // runs one simulated build and insists it succeeded, naming the step so a failure says where the lifecycle broke
    private E2EResult Build(string step, PackageScenario scenario, PlaybookTarget? entry = null)
    {
        this._output.WriteLine($"=== {step} ===="); // the progress below is this step's
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        result.ExitCode.Should().Be(0, $"step '{step}' should succeed, its log was:{Environment.NewLine}{result.Log.TakeLast(50)}");
        return result;
    }

    private static string[] Tags(PackageScenario scenario) =>
        scenario.Fixture.Git.GetTagsMergedInto("main").Where(t => !t.Contains('-', StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();

    private static string LibVersionInComponentVersionsTag(PackageScenario scenario)
    {
        var message = scenario.Fixture.Git.GetTagMessage("component-versions");
        return Regex.Match(message ?? string.Empty, "\"Version\"\\s*:\\s*\"(?<version>[^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups["version"].Value;
    }

    // where a repository sits just after `released` shipped: the next release branch is open and is the default branch
    private static PackageScenario JustAfter(string released, string nextReleaseBranch)
    {
        var scenario = new PackageScenario(releasedVersion: released);
        scenario.Fixture.Git.RemoteBranches = [nextReleaseBranch];
        scenario.Fixture.Github.DefaultBranch = nextReleaseBranch;
        return scenario;
    }

    // the four stages every release goes through, on its release branch: a pull request into it, the release candidate, the versioning pull
    // request into main, and the promote workflow on main that ships it
    private void ShipRelease(PackageScenario scenario, string previous, string release, int firstPullRequest, long firstRun)
    {
        var branch = $"release-{release}";
        var git = scenario.Fixture.Git;
        var pullRequest = Regex.Escape(previous);
        var shipping = Regex.Escape(release);

        var pr = this.Build($"pull request into {branch}", scenario.PullRequestBuild("feat/change", branch, number: firstPullRequest).Expecting("DotNetCompile").ExpectingWork("github: comment on pull request"));
        pr.Log.Should().MatchRegex($@"src/Lib @ {pullRequest} => {shipping}-pull-{firstPullRequest}");
        git.TagCalls.Should().BeEmpty("a pull request records nothing");
        scenario.Fixture.Github.UpsertCommentCalls.Should().NotBeEmpty("a pull request build reports back on the pull request");

        var candidate = this.Build(
            $"push to {branch} (release candidate)",
            scenario.PushBuild(branch, runId: firstRun).Expecting("DotNetCompile", "DotNetNugetPack", "CoreWorkflowTasks").ExpectingWork($"git: tag {release}-components"));
        candidate.Log.Should().MatchRegex($@"src/Lib @ {pullRequest} => {shipping}-rc\.\d+");
        git.GetTagRefs($"{release}-components").Should().ContainSingle("the candidate records the component versions for the versioning pull request");

        this.Build(
            $"versioning pull request {branch} into main",
            scenario.PullRequestBuild(branch, "main", number: firstPullRequest + 1).Expecting("CoreWorkflowTasks").ExpectingWork($"git: tag vnext-{release}"));
        git.GetTagRefs($"vnext-{release}").Should().ContainSingle("the versioning pull request marks the version about to be released");

        this.Build(
                $"promote {release} on main",
                scenario.PushBuild("main", runId: firstRun + 1).Expecting("CoreWorkflowTasks").ExpectingWork($"git: tag {release}", $"github: create release {release}"),
                PlaybookTarget.Promote)
            .Log.Should().Contain($"Calculated Build Version: {release} for type Release");
        git.GetTagRefs("vnext-*").Should().BeEmpty("the marker is removed once the version has shipped");
        git.GetTagRefs($"{release}-components").Should().BeEmpty("the candidate record is cleared when its version ships");
        Tags(scenario).Should().Contain(release);
        LibVersionInComponentVersionsTag(scenario).Should().Be(release);
    }

    [Fact]
    public void AMinorRelease_FromPullRequestThroughCandidateAndVersioningPullRequestToTheTag()
    {
        using var scenario = JustAfter("1.0.0", "release-1.1.0");
        var git = scenario.Fixture.Git;
        var github = scenario.Fixture.Github;

        this.ShipRelease(scenario, previous: "1.0.0", release: "1.1.0", firstPullRequest: 1, firstRun: 101);

        Tags(scenario).Should().Equal("1.0.0", "1.1.0");
        git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0"], "the next release branch replaces the one just released");
        github.DefaultBranch.Should().Be("release-1.2.0");
        github.CreateReleaseCalls.Select(r => r.Tag).Should().Equal("1.1.0");
    }

    [Fact]
    public void AHotfix_CutFromMainThenFixedAndReleasedThroughTheSameProcess()
    {
        // 1.1.0 is out and the primary release branch, release-1.2.0, is open and the default
        using var scenario = JustAfter("1.1.0", "release-1.2.0");
        var git = scenario.Fixture.Git;
        var github = scenario.Fixture.Github;

        this.Build("cut the hotfix branch", scenario.ReleaseHotFixWorkflow().Expecting("CutHotFixBranch", "ReleaseHotFix"), PlaybookTarget.ReleaseHotFix);
        git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0", "release-1.1.1"], "the hotfix branch sits beside the primary release branch");
        git.PushCalls.Should().ContainSingle().Which.RefSpec.Should().Be("origin/main:refs/heads/release-1.1.1", "it is cut from the released code on main");
        github.DefaultBranch.Should().Be("release-1.2.0", "cutting a hotfix does not change the default branch");
        github.SetDefaultBranchCalls.Should().BeEmpty();

        this.ShipRelease(scenario, previous: "1.1.0", release: "1.1.1", firstPullRequest: 3, firstRun: 104);

        Tags(scenario).Should().Equal("1.1.0", "1.1.1");
        git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0"], "releasing the hotfix removes only the hotfix branch");
        github.DefaultBranch.Should().Be("release-1.2.0");
        github.SetDefaultBranchCalls.Should().BeEmpty("the primary release branch was already the default");
        github.CreateReleaseCalls.Select(r => r.Tag).Should().Equal("1.1.1");
    }

    [Fact]
    public void AMajorRelease_CutFromThePrimaryReleaseBranchThenReleasedThroughTheSameProcess()
    {
        // 1.1.1 is out and the primary release branch, release-1.2.0, is open and the default
        using var scenario = JustAfter("1.1.1", "release-1.2.0");
        var git = scenario.Fixture.Git;
        var github = scenario.Fixture.Github;

        this.Build("cut the major release branch", scenario.ReleaseMajorWorkflow().Expecting("CutMajorBranch", "ReleaseMajor"), PlaybookTarget.ReleaseMajor);
        git.RemoteBranches.Should().BeEquivalentTo(["release-2.0.0"], "the new major branch replaces the old release branch");
        github.DefaultBranch.Should().Be("release-2.0.0");
        github.RetargetCalls.Should().Equal([("release-1.2.0", "release-2.0.0")]);

        this.ShipRelease(scenario, previous: "1.1.1", release: "2.0.0", firstPullRequest: 5, firstRun: 106);

        Tags(scenario).Should().Equal("1.1.1", "2.0.0");
        git.RemoteBranches.Should().BeEquivalentTo(["release-2.1.0"], "one release branch is open at the end, ready for the next release");
        github.DefaultBranch.Should().Be("release-2.1.0");
        github.CreateReleaseCalls.Select(r => r.Tag).Should().Equal("2.0.0");
    }
}
