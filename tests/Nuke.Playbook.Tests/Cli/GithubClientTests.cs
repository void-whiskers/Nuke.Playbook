using System.Net;
using AwesomeAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Cli.Internal;
using Nuke.Playbook.Exceptions;
using Octokit;
using Octokit.Internal;

namespace Nuke.Playbook.Tests.Cli;

// contract tests: the real GithubClient over a substituted Octokit, so the calls it makes (and what it
// does with the answers) are specified. Octokit's models have no usable constructors, so the answers are
// deserialised from the JSON GitHub would send.
public sealed class GithubClientTests
{
    private const string Repo = "owner/repo";
    private const string Token = "token";

    private static readonly SimpleJsonSerializer _json = new();
    private static readonly int[] _attempts = [1, 2, 1];

    private readonly IGitHubClient _api = Substitute.For<IGitHubClient>();
    private readonly GithubClient _client;

    public GithubClientTests()
    {
        this._client = new GithubClient(new FixedFactory(this._api));
    }

    private static T Model<T>(string json) => _json.Deserialize<T>(json);

    private static NotFoundException NotFound() => new("not found", HttpStatusCode.NotFound);

    private void PullRequestIs(int number, string title, string? body, params string[] labels) =>
        this._api.PullRequest.Get("owner", "repo", number).Returns(Model<PullRequest>(
            $$"""{"number":{{number}},"title":"{{title}}","body":{{(body is null ? "null" : $"\"{body}\"")}},"labels":[{{string.Join(",", labels.Select(l => $$"""{"name":"{{l}}"}"""))}}]}"""));

    private void IssueExists(long number) =>
        this._api.Issue.Get("owner", "repo", (int)number).Returns(Model<Issue>($$"""{"number":{{number}},"title":"issue {{number}}"}"""));

    [Fact]
    public async Task GetPrReferencedIssues_ReturnsTheIssuesNamedInTheTitleAndBody()
    {
        this.PullRequestIs(7, "Fix #12", "Also closes #13. See #12 again.");
        this.IssueExists(12);
        this.IssueExists(13);

        var issues = await this._client.GetPrReferencedIssuesAsync(Repo, 7, Token).ConfigureAwait(true);

        issues.Should().BeEquivalentTo("12", "13");
    }

    [Fact]
    public async Task GetPrReferencedIssues_DropsReferencesThatAreNotIssuesInTheRepository()
    {
        this.PullRequestIs(7, "Fix #12", "relates to #99");
        this.IssueExists(12);
        this._api.Issue.Get("owner", "repo", 99).ThrowsAsync(NotFound());

        var issues = await this._client.GetPrReferencedIssuesAsync(Repo, 7, Token).ConfigureAwait(true);

        issues.Should().BeEquivalentTo("12");
    }

    [Fact]
    public async Task GetPrReferencedIssues_ForAPullRequestWithNoBody_ReadsTheTitleOnly()
    {
        this.PullRequestIs(7, "Fix #12", null);
        this.IssueExists(12);

        var issues = await this._client.GetPrReferencedIssuesAsync(Repo, 7, Token).ConfigureAwait(true);

        issues.Should().BeEquivalentTo("12");
    }

    [Fact]
    public async Task GetPrLabels_ReturnsTheLabelNames_IgnoringCase()
    {
        this.PullRequestIs(7, "title", null, "Major", "hotfix");

        var labels = await this._client.GetPrLabelsAsync(Repo, 7, Token).ConfigureAwait(true);

        labels.Should().HaveCount(2);
        labels.Contains("MAJOR").Should().BeTrue();
        labels.Contains("Hotfix").Should().BeTrue();
    }

    [Fact]
    public async Task GetSequentialBuildNumber_IsTheTotalOfEveryRunAttemptForTheBranchAndEvent()
    {
        this._api.Actions.Workflows.Runs.Get("owner", "repo", 42L).Returns(Model<WorkflowRun>("""{"id":42,"workflow_id":9}"""));
        this._api.Actions.Workflows.Runs
            .ListByWorkflow("owner", "repo", 9L, Arg.Any<WorkflowRunsRequest>(), Arg.Any<ApiOptions>())
            .Returns(Model<WorkflowRunsResponse>($$"""{"total_count":3,"workflow_runs":[{{string.Join(",", _attempts.Select(a => $$"""{"run_attempt":{{a}}}"""))}}]}"""));

        var number = await this._client.GetSequentialBuildNumberAsync(Repo, 42, "feature", "pull_request", Token).ConfigureAwait(true);

        number.Should().Be("4");
        await this._api.Actions.Workflows.Runs.Received(1).ListByWorkflow(
            "owner", "repo", 9L, Arg.Is<WorkflowRunsRequest>(r => r.Branch == "feature" && r.Event == "pull_request"), Arg.Any<ApiOptions>()).ConfigureAwait(true);
    }

    [Fact]
    public async Task GetSequentialBuildNumber_KeepsReadingPagesWhileTheyAreFull()
    {
        this._api.Actions.Workflows.Runs.Get("owner", "repo", 42L).Returns(Model<WorkflowRun>("""{"id":42,"workflow_id":9}"""));
        static WorkflowRunsResponse Page(int runs, int attempt) =>
            Model<WorkflowRunsResponse>($$"""{"total_count":{{runs}},"workflow_runs":[{{string.Join(",", Enumerable.Repeat($$"""{"run_attempt":{{attempt}}}""", runs))}}]}""");
        this._api.Actions.Workflows.Runs
            .ListByWorkflow("owner", "repo", 9L, Arg.Any<WorkflowRunsRequest>(), Arg.Is<ApiOptions>(o => o.StartPage == 1)).Returns(Page(100, 1));
        this._api.Actions.Workflows.Runs
            .ListByWorkflow("owner", "repo", 9L, Arg.Any<WorkflowRunsRequest>(), Arg.Is<ApiOptions>(o => o.StartPage == 2)).Returns(Page(3, 2));

        var number = await this._client.GetSequentialBuildNumberAsync(Repo, 42, "main", "push", Token).ConfigureAwait(true);

        number.Should().Be("106");
    }

    [Fact]
    public async Task GetReleaseNotes_ReadsTheReleaseNotesSectionOfEachIssue()
    {
        this._api.Issue.Get("owner", "repo", 12).Returns(Model<Issue>(
            """{"number":12,"title":"Add thing","html_url":"https://github.com/owner/repo/issues/12","body":"Intro\n\n## Release Notes\nAdds the thing.\n\n## Other\nignored"}"""));

        var notes = await this._client.GetReleaseNotesAsync(Repo, new HashSet<string>(StringComparer.Ordinal) { "12" }, Token).ConfigureAwait(true);

        var note = notes.Should().ContainSingle().Subject;
        note.IssueId.Should().Be("12");
        note.IssueTitle.Should().Be("Add thing");
        note.IssueUrl.Should().Be("https://github.com/owner/repo/issues/12");
        note.Notes.Should().Be("Adds the thing.");
    }
    [Theory]
    [InlineData("#")]
    [InlineData("##")]
    [InlineData("###")]
    [InlineData("####")]
    public async Task GetReleaseNotes_AcceptsTheHeadingAtOneToFourLevels(string hashes)
    {
        this._api.Issue.Get("owner", "repo", 12).Returns(Model<Issue>(
            $$"""{"number":12,"title":"Add thing","body":"Intro\n\n{{hashes}} Release Notes\nAdds the thing.\n"}"""));

        var notes = await this._client.GetReleaseNotesAsync(Repo, new HashSet<string>(StringComparer.Ordinal) { "12" }, Token).ConfigureAwait(true);

        notes.Should().ContainSingle().Which.Notes.Should().Be("Adds the thing.");
    }

    [Fact]
    public async Task GetReleaseNotes_IgnoresAHeadingOfFiveLevels()
    {
        this._api.Issue.Get("owner", "repo", 12).Returns(Model<Issue>("""{"number":12,"title":"Add thing","body":"##### Release Notes\nAdds the thing."}"""));

        var notes = await this._client.GetReleaseNotesAsync(Repo, new HashSet<string>(StringComparer.Ordinal) { "12" }, Token).ConfigureAwait(true);

        notes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("# Next")]
    [InlineData("### Next")]
    [InlineData("#### Next")]
    public async Task GetReleaseNotes_EndsTheSectionAtTheNextHeadingOfAnyLevelUpToFour(string next)
    {
        this._api.Issue.Get("owner", "repo", 12).Returns(Model<Issue>(
            $$"""{"number":12,"title":"Add thing","body":"### Release Notes\n- one\n- two\n\n{{next}}\nignored"}"""));

        var notes = await this._client.GetReleaseNotesAsync(Repo, new HashSet<string>(StringComparer.Ordinal) { "12" }, Token).ConfigureAwait(true);

        notes.Should().ContainSingle().Which.Notes.Should().Be("- one\n- two");
    }


    [Fact]
    public async Task GetReleaseNotes_SkipsIssuesWithoutTheSectionOrThatDoNotExist()
    {
        this._api.Issue.Get("owner", "repo", 12).Returns(Model<Issue>("""{"number":12,"title":"No notes","body":"just a description"}"""));
        this._api.Issue.Get("owner", "repo", 13).Returns(Model<Issue>("""{"number":13,"title":"No body"}"""));
        this._api.Issue.Get("owner", "repo", 14).ThrowsAsync(NotFound());

        var notes = await this._client.GetReleaseNotesAsync(Repo, new HashSet<string>(StringComparer.Ordinal) { "12", "13", "14" }, Token).ConfigureAwait(true);

        notes.Should().BeEmpty();
    }

    [Fact]
    public async Task EnsureDraftRelease_CreatesADraftReleaseForTheTagWithTheTitleAndBody()
    {
        await this._client.EnsureDraftReleaseAsync(Repo, "v1.2.0", "Lib 1.2.0", "the notes", Token).ConfigureAwait(true);

        await this._api.Repository.Release.Received(1).Create("owner", "repo",
            Arg.Is<NewRelease>(r => r.TagName == "v1.2.0" && r.Name == "Lib 1.2.0" && r.Body == "the notes" && r.Draft)).ConfigureAwait(true);
    }


    [Fact]
    public async Task EnsureDraftRelease_ForATagThatHasAReleaseAlready_CreatesNothing()
    {
        this._api.Repository.Release.GetAll("owner", "repo").Returns(new List<Release> { Model<Release>("""{"id":1,"tag_name":"v1.2.0","draft":true}""") });

        await this._client.EnsureDraftReleaseAsync(Repo, "v1.2.0", "Lib 1.2.0", "the notes", Token).ConfigureAwait(true);

        await this._api.Repository.Release.DidNotReceive().Create(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NewRelease>()).ConfigureAwait(true);
    }

    [Fact]
    public async Task PublishRelease_OfADraft_TakesItOutOfDraft()
    {
        this._api.Repository.Release.GetAll("owner", "repo").Returns(new List<Release> { Model<Release>("""{"id":7,"tag_name":"v1.2.0","draft":true}""") });

        await this._client.PublishReleaseAsync(Repo, "v1.2.0", Token).ConfigureAwait(true);

        await this._api.Repository.Release.Received(1).Edit("owner", "repo", 7, Arg.Is<ReleaseUpdate>(u => u.Draft == false)).ConfigureAwait(true);
    }

    [Fact]
    public async Task PublishRelease_OfAReleaseThatIsPublishedAlready_ChangesNothing()
    {
        this._api.Repository.Release.GetAll("owner", "repo").Returns(new List<Release> { Model<Release>("""{"id":7,"tag_name":"v1.2.0","draft":false}""") });

        await this._client.PublishReleaseAsync(Repo, "v1.2.0", Token).ConfigureAwait(true);

        await this._api.Repository.Release.DidNotReceive().Edit("owner", "repo", 7, Arg.Any<ReleaseUpdate>()).ConfigureAwait(true);
    }

    [Fact]
    public async Task PublishRelease_ForATagWithNoRelease_Fails()
    {
        this._api.Repository.Release.GetAll("owner", "repo").Returns(new List<Release>());

        var act = () => this._client.PublishReleaseAsync(Repo, "v1.2.0", Token);

        (await act.Should().ThrowAsync<ReleaseWorkflowException>().ConfigureAwait(true)).Which.Message.Should().Contain("v1.2.0");
    }


    private static MemoryStream Content(string text) => new(System.Text.Encoding.UTF8.GetBytes(text));

    private void ADraftRelease(params string[] assetsAsNameAndSize)
    {
        this._api.Repository.Release.GetAll("owner", "repo").Returns(new List<Release> { Model<Release>("""{"id":7,"tag_name":"v1.2.0","draft":true}""") });
        this._api.Repository.Release.GetAllAssets("owner", "repo", 7)
            .Returns(assetsAsNameAndSize.Select((a, i) => Model<ReleaseAsset>($$"""{"id":{{100 + i}},"name":"{{a.Split(':')[0]}}","size":{{a.Split(':')[1]}}}""")).ToList());
    }

    [Fact]
    public async Task EnsureReleaseAsset_ForAnAssetTheReleaseDoesNotHave_UploadsIt()
    {
        this.ADraftRelease();
        using var content = Content("{}");

        await this._client.EnsureReleaseAssetAsync(Repo, "v1.2.0", "Lib.cdx.json", content, Token).ConfigureAwait(true);

        await this._api.Repository.Release.Received(1).UploadAsset(Arg.Is<Release>(r => r.Id == 7), Arg.Is<ReleaseAssetUpload>(u => u.FileName == "Lib.cdx.json")).ConfigureAwait(true);
    }

    [Fact]
    public async Task EnsureReleaseAsset_ForAnAssetThatIsThereWithTheSameSize_DoesNothing()
    {
        this.ADraftRelease("Lib.cdx.json:2");
        using var content = Content("{}");

        await this._client.EnsureReleaseAssetAsync(Repo, "v1.2.0", "Lib.cdx.json", content, Token).ConfigureAwait(true);

        await this._api.Repository.Release.DidNotReceive().UploadAsset(Arg.Any<Release>(), Arg.Any<ReleaseAssetUpload>()).ConfigureAwait(true);
        await this._api.Repository.Release.DidNotReceive().DeleteAsset("owner", "repo", Arg.Any<int>()).ConfigureAwait(true);
    }

    [Fact]
    public async Task EnsureReleaseAsset_ForAnAssetThatIsThereWithAnotherSize_ReplacesIt()
    {
        this.ADraftRelease("Lib.cdx.json:99");
        using var content = Content("{}");

        await this._client.EnsureReleaseAssetAsync(Repo, "v1.2.0", "Lib.cdx.json", content, Token).ConfigureAwait(true);

        await this._api.Repository.Release.Received(1).DeleteAsset("owner", "repo", 100).ConfigureAwait(true);
        await this._api.Repository.Release.Received(1).UploadAsset(Arg.Any<Release>(), Arg.Is<ReleaseAssetUpload>(u => u.FileName == "Lib.cdx.json")).ConfigureAwait(true);
    }

    [Fact]
    public async Task EnsureReleaseAsset_ForATagWithNoRelease_Fails()
    {
        this._api.Repository.Release.GetAll("owner", "repo").Returns(new List<Release>());
        var act = async () =>
        {
            using var content = Content("{}");
            await this._client.EnsureReleaseAssetAsync(Repo, "v1.2.0", "Lib.cdx.json", content, Token).ConfigureAwait(true);
        };

        (await act.Should().ThrowAsync<ReleaseWorkflowException>().ConfigureAwait(true)).Which.Message.Should().Contain("Lib.cdx.json");
    }

    [Fact]
    public async Task FindOpenPullRequest_IsTheNumberOfTheOpenPullRequestFromTheHeadIntoTheBase_OrNull()
    {
        this._api.PullRequest.GetAllForRepository("owner", "repo", Arg.Is<PullRequestRequest>(r => r.State == ItemStateFilter.Open && r.Base == "release-1.2.0" && r.Head == "owner:hotfix-merge/x"))
            .Returns(new List<PullRequest> { Model<PullRequest>("""{"number":9}""") });
        this._api.PullRequest.GetAllForRepository("owner", "repo", Arg.Is<PullRequestRequest>(r => r.Head == "owner:other"))
            .Returns(new List<PullRequest>());

        (await this._client.FindOpenPullRequestAsync(Repo, "hotfix-merge/x", "release-1.2.0", Token).ConfigureAwait(true)).Should().Be(9);
        (await this._client.FindOpenPullRequestAsync(Repo, "other", "release-1.2.0", Token).ConfigureAwait(true)).Should().BeNull();
    }

    [Fact]
    public async Task GetIssueLabels_IsTheLabelsOfEveryIssueAndPullRequestTogether_LeavingOutANumberThatIsNeither()
    {
        this._api.Issue.Labels.GetAllForIssue("owner", "repo", 12).Returns(new List<Label> { Model<Label>("""{"name":"Version:All"}"""), Model<Label>("""{"name":"bug"}""") });
        this._api.Issue.Labels.GetAllForIssue("owner", "repo", 13).Returns(new List<Label> { Model<Label>("""{"name":"deploy:staging"}""") });
        this._api.Issue.Labels.GetAllForIssue("owner", "repo", 99).ThrowsAsync(NotFound());

        var labels = await this._client.GetIssueLabelsAsync(Repo, new HashSet<string>(StringComparer.Ordinal) { "12", "13", "99" }, Token).ConfigureAwait(true);

        labels.Should().BeEquivalentTo(["Version:All", "bug", "deploy:staging"]);
        labels.Contains("VERSION:ALL").Should().BeTrue("label names are matched without regard to case");
    }
    [Fact]
    public async Task GetDefaultBranch_ReturnsTheRepositoriesDefaultBranch()
    {
        this._api.Repository.Get("owner", "repo").Returns(Model<Repository>("""{"default_branch":"release-1.2.0"}"""));

        var branch = await this._client.GetDefaultBranchAsync(Repo, Token).ConfigureAwait(true);

        branch.Should().Be("release-1.2.0");
    }

    [Fact]
    public async Task SetDefaultBranch_EditsTheRepositoryWithTheNewDefaultBranch()
    {
        await this._client.SetDefaultBranchAsync(Repo, "release-1.3.0", Token).ConfigureAwait(true);

        await this._api.Repository.Received(1).Edit("owner", "repo",
            Arg.Is<RepositoryUpdate>(u => u.DefaultBranch == "release-1.3.0" && u.Name == "repo")).ConfigureAwait(true);
    }

    [Fact]
    public async Task GetOpenPullRequestNumbers_ListsTheOpenPullRequestsBasedOnTheBranch()
    {
        this._api.PullRequest.GetAllForRepository("owner", "repo", Arg.Is<PullRequestRequest>(r => r.State == ItemStateFilter.Open && r.Base == "release-1.2.0"))
            .Returns(new List<PullRequest> { Model<PullRequest>("""{"number":5}"""), Model<PullRequest>("""{"number":6}""") });

        var numbers = await this._client.GetOpenPullRequestNumbersAsync(Repo, "release-1.2.0", Token).ConfigureAwait(true);

        numbers.Should().Equal(5, 6);
    }

    [Fact]
    public async Task RetargetOpenPullRequests_MovesEveryOpenPullRequestOfTheOldBranchOntoTheNewOne()
    {
        this._api.PullRequest.GetAllForRepository("owner", "repo", Arg.Is<PullRequestRequest>(r => r.State == ItemStateFilter.Open && r.Base == "release-1.2.0"))
            .Returns(new List<PullRequest> { Model<PullRequest>("""{"number":5}"""), Model<PullRequest>("""{"number":6}""") });

        await this._client.RetargetOpenPullRequestsAsync(Repo, "release-1.2.0", "release-1.3.0", Token).ConfigureAwait(true);

        await this._api.PullRequest.Received(1).Update("owner", "repo", 5, Arg.Is<PullRequestUpdate>(u => u.Base == "release-1.3.0")).ConfigureAwait(true);
        await this._api.PullRequest.Received(1).Update("owner", "repo", 6, Arg.Is<PullRequestUpdate>(u => u.Base == "release-1.3.0")).ConfigureAwait(true);
    }

    [Fact]
    public async Task RetargetOpenPullRequests_WithNoOpenPullRequests_ChangesNothing()
    {
        this._api.PullRequest.GetAllForRepository("owner", "repo", Arg.Any<PullRequestRequest>()).Returns(new List<PullRequest>());

        await this._client.RetargetOpenPullRequestsAsync(Repo, "release-1.2.0", "release-1.3.0", Token).ConfigureAwait(true);

        await this._api.PullRequest.DidNotReceiveWithAnyArgs().Update(default!, default!, default, default!).ConfigureAwait(true);
    }

    [Fact]
    public async Task MergeBranch_MakesAMergeCommitWithTheMessage()
    {
        this._api.Repository.Merging.Create("owner", "repo", Arg.Is<NewMerge>(m => m.Base == "release-1.2.0" && m.Head == "main" && m.CommitMessage == "the message"))
            .Returns(Model<Merge>("""{"sha":"abc"}"""));

        var outcome = await this._client.MergeBranchAsync(Repo, "release-1.2.0", "main", "the message", Token).ConfigureAwait(true);

        outcome.Should().Be(MergeOutcome.Merged);
    }

    [Fact]
    public async Task MergeBranch_WhenGitHubHasNothingToMerge_IsUpToDate()
    {
        // the API answers 204, which Octokit gives as null
        this._api.Repository.Merging.Create("owner", "repo", Arg.Any<NewMerge>()).Returns(Task.FromResult<Merge>(null!));

        var outcome = await this._client.MergeBranchAsync(Repo, "release-1.2.0", "main", "message", Token).ConfigureAwait(true);

        outcome.Should().Be(MergeOutcome.AlreadyUpToDate);
    }

    [Fact]
    public async Task MergeBranch_WhenTheBranchesConflict_IsAConflictNotAnError()
    {
        this._api.Repository.Merging.Create("owner", "repo", Arg.Any<NewMerge>()).ThrowsAsync(new ApiException("conflict", HttpStatusCode.Conflict));

        var outcome = await this._client.MergeBranchAsync(Repo, "release-1.2.0", "main", "message", Token).ConfigureAwait(true);

        outcome.Should().Be(MergeOutcome.Conflict);
    }

    [Fact]
    public async Task MergeBranch_WhenGitHubFailsInAnyOtherWay_Throws()
    {
        this._api.Repository.Merging.Create("owner", "repo", Arg.Any<NewMerge>()).ThrowsAsync(new ApiException("forbidden", HttpStatusCode.Forbidden));

        var act = () => this._client.MergeBranchAsync(Repo, "release-1.2.0", "main", "message", Token);

        await act.Should().ThrowAsync<ApiException>().ConfigureAwait(true);
    }

    [Fact]
    public async Task CreateBranch_MakesTheBranchAtTheTipOfTheSource()
    {
        this._api.Git.Reference.Get("owner", "repo", "heads/main").Returns(Model<Reference>("""{"ref":"refs/heads/main","object":{"sha":"c0ffee"}}"""));

        var created = await this._client.CreateBranchAsync(Repo, "hotfix-merge/1.1.1-into-release-1.2.0", "main", Token).ConfigureAwait(true);

        created.Should().BeTrue();
        await this._api.Git.Reference.Received(1).Create("owner", "repo", Arg.Is<NewReference>(r => r.Ref == "refs/heads/hotfix-merge/1.1.1-into-release-1.2.0" && r.Sha == "c0ffee")).ConfigureAwait(true);
    }

    [Fact]
    public async Task CreateBranch_WhenItAlreadyExists_MakesNothingAndSaysSo()
    {
        this._api.Git.Reference.Get("owner", "repo", "heads/main").Returns(Model<Reference>("""{"ref":"refs/heads/main","object":{"sha":"c0ffee"}}"""));
        this._api.Git.Reference.Create("owner", "repo", Arg.Any<NewReference>()).ThrowsAsync(new ApiValidationException());

        var created = await this._client.CreateBranchAsync(Repo, "hotfix-merge/x", "main", Token).ConfigureAwait(true);

        created.Should().BeFalse();
    }

    [Fact]
    public async Task CreatePullRequest_OpensItFromTheHeadIntoTheBaseAndGivesItsNumber()
    {
        this._api.PullRequest.Create("owner", "repo", Arg.Is<NewPullRequest>(p => p.Head == "hotfix-merge/x" && p.Base == "release-1.2.0" && p.Title == "title" && p.Body == "body"))
            .Returns(Model<PullRequest>("""{"number":44}"""));

        var number = await this._client.CreatePullRequestAsync(Repo, "hotfix-merge/x", "release-1.2.0", "title", "body", Token).ConfigureAwait(true);

        number.Should().Be(44);
    }

    [Fact]
    public async Task ApprovePullRequest_SubmitsAnApprovingReview()
    {
        await this._client.ApprovePullRequestAsync(Repo, 44, Token).ConfigureAwait(true);

        await this._api.PullRequest.Review.Received(1).Create("owner", "repo", 44, Arg.Is<PullRequestReviewCreate>(r => r.Event == PullRequestReviewEvent.Approve)).ConfigureAwait(true);
    }

    [Fact]
    public async Task UpsertPrComment_WithNoCommentOfOurs_CreatesOneCarryingTheMarker()
    {
        this._api.Issue.Comment.GetAllForIssue("owner", "repo", 7)
            .Returns(new List<IssueComment> { Model<IssueComment>("""{"id":1,"body":"someone else's comment"}""") });

        await this._client.UpsertPrCommentAsync(Repo, 7, "summary", Token).ConfigureAwait(true);

        await this._api.Issue.Comment.Received(1).Create("owner", "repo", 7, Arg.Is<string>(b => b.Contains("<!-- nuke-playbook-build-summary -->", StringComparison.Ordinal) && b.EndsWith("summary", StringComparison.Ordinal))).ConfigureAwait(true);
        await this._api.Issue.Comment.DidNotReceiveWithAnyArgs().Update(default!, default!, default, default!).ConfigureAwait(true);
    }

    [Fact]
    public async Task UpsertPrComment_WithACommentOfOurs_UpdatesItInPlace()
    {
        this._api.Issue.Comment.GetAllForIssue("owner", "repo", 7).Returns(new List<IssueComment>
        {
            Model<IssueComment>("""{"id":1,"body":"someone else's comment"}"""),
            Model<IssueComment>("""{"id":2,"body":"<!-- nuke-playbook-build-summary -->\nold summary"}"""),
        });

        await this._client.UpsertPrCommentAsync(Repo, 7, "new summary", Token).ConfigureAwait(true);

        await this._api.Issue.Comment.Received(1).Update("owner", "repo", 2L, Arg.Is<string>(b => b.EndsWith("new summary", StringComparison.Ordinal))).ConfigureAwait(true);
        await this._api.Issue.Comment.DidNotReceiveWithAnyArgs().Create(default!, default!, default, default!).ConfigureAwait(true);
    }

    // NSubstitute cannot proxy the internal factory interface without widening InternalsVisibleTo, so this is a plain double
    private sealed class FixedFactory : IGitHubApiClientFactory
    {
        private readonly IGitHubClient _api;

        public FixedFactory(IGitHubClient api)
        {
            this._api = api;
        }

        public IGitHubClient Create(string gitHubToken) => this._api;
    }
}
