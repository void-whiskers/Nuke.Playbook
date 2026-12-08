using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Changes;
using Nuke.Playbook.EndToEnd.Harness;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// The "## Release Notes" of the issues a change refers to - named in a commit message, or in the pull request's own title or body - and where
// they end up: the pull request comment, the GitHub release and tag of a release, and the Octopus release. The GitHub client is a fake that
// holds the notes each issue has and says which issues it was asked about.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class ReleaseNotesEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public ReleaseNotesEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static ReleaseNote Note(string issue, string text) =>
        new() { IssueId = issue, IssueTitle = $"Issue {issue}", IssueUrl = $"https://github.com/{PackageScenario.Repo}/issues/{issue}", Notes = text };

    private static PackageScenario Scenario()
    {
        var scenario = new PackageScenario();
        scenario.Fixture.Github.ReleaseNotes =
        [
            Note("12", "Widgets can now be resized."),
            Note("13", "Gadgets are faster."),
            Note("99", "Nothing to do with this change."),
        ];
        return scenario;
    }

    private E2EResult Run(PackageScenario scenario, PlaybookTarget? entry = null)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public void ThePullRequestComment_HasTheNotesOfTheIssuesNamedInACommitAndInThePullRequest_AndOfNoOthers()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.CommitMessages = ["feat: resize widgets, closes #12"];
        scenario.Fixture.Github.PrReferencedIssues = new HashSet<string>(StringComparer.Ordinal) { "13" };
        scenario.PullRequestBuild("feat/widget", "release-1.1.0", number: 5);

        scenario.Expecting("CoreWorkflowTasks");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.ReleaseNoteRequests.Should().ContainSingle().Which.Should().BeEquivalentTo(["12", "13", "5"], "the pull request itself is looked up too");
        // the comment is first posted when the build starts and updated as it finishes: the last one is the one left on the pull request
        var (pullRequest, comment) = scenario.Fixture.Github.UpsertCommentCalls.Last();
        pullRequest.Should().Be(5);
        comment.Should().Contain("Widgets can now be resized.").And.Contain("Gadgets are faster.")
            .And.Contain("Issue 12").And.Contain("Issue 13")
            .And.Contain($"https://github.com/{PackageScenario.Repo}/issues/12")
            .And.NotContain("Nothing to do with this change.");
    }


    [Fact]
    public void ThePullRequestsOwnReleaseNotes_AreInItsComment_WhenNoIssueIsNamedAtAll()
    {
        using var scenario = Scenario();
        scenario.Fixture.Github.ReleaseNotes = [Note("5", "Resizing a widget keeps its aspect ratio.")];
        scenario.PullRequestBuild("feat/widget", "release-1.1.0", number: 5);

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().Contain("Resizing a widget keeps its aspect ratio.").And.Contain("Issue 5");
    }
    [Fact]
    public void ABuildThatNamesNoIssues_AsksOnlyForTheNotesOfThePullRequestItself()
    {
        using var scenario = Scenario();
        scenario.PullRequestBuild("feat/widget", "release-1.1.0", number: 5);

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.ReleaseNoteRequests.Should().ContainSingle().Which.Should().BeEquivalentTo(["5"], "with no issue named only the pull request is looked up");
        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Should().NotContain("Widgets can now be resized.");
    }

    [Fact]
    public void AnIssueNamedByACommitAndByThePullRequest_IsAskedForOnce()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.CommitMessages = ["fix #12", "also fixes #12"];
        scenario.Fixture.Github.PrReferencedIssues = new HashSet<string>(StringComparer.Ordinal) { "12" };
        scenario.PullRequestBuild("feat/widget", "release-1.1.0", number: 5);

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.ReleaseNoteRequests.Should().ContainSingle().Which.Should().BeEquivalentTo(["12", "5"]);
        scenario.Fixture.Github.UpsertCommentCalls.Last().Body.Split("Widgets can now be resized.").Should().HaveCount(2, "the note appears once");
    }

    [Fact]
    public void ARelease_HasTheNotesInItsGitHubReleaseAndItsTag()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        scenario.Fixture.Git.CommitMessages = ["feat: resize widgets, closes #12"];

        this.Run(scenario.PushBuild("release-1.1.0", runId: 101)).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7)).ExitCode.Should().Be(0);
        scenario.Expecting("DotNetPromote", "CoreWorkflowTasks");
        var release = this.Run(scenario.PushBuild("main", runId: 103), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        var (tag, _, body) = scenario.Fixture.Github.CreateReleaseCalls.Should().ContainSingle().Which;
        tag.Should().Be("1.1.0");
        body.Should().Contain("Widgets can now be resized.").And.NotContain("Gadgets are faster.");
        scenario.Fixture.Git.TagCalls.Should().Contain(t => t.Name == "1.1.0" && t.Message.Contains("Widgets can now be resized.", StringComparison.Ordinal));
    }
}
