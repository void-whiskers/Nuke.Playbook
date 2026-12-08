using System.Globalization;
using System.Text.RegularExpressions;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.Internal;
using Octokit;
using Serilog;

namespace Nuke.Playbook.Cli.Internal;

internal sealed class GithubClient : IGithubClient
{
    // one comment per PR, updated in place on rebuild rather than a new comment every run - a hidden
    // marker in the body is how we recognise "our" comment on the next run.
    private const string PrCommentMarker = "<!-- nuke-playbook-build-summary -->";

    private static readonly Regex _releaseNotesSectionPattern = new(
        @"^#{1,4}\s*Release Notes\s*$(?<content>.*?)(?=^#{1,4}\s|\z)",
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    private readonly IGitHubApiClientFactory _clients;

    public GithubClient(IGitHubApiClientFactory clients)
    {
        this._clients = clients;
    }

    // title/body can reference issues too (including "Fixes #123"/"Closes #123" style closing keywords -
    // those still contain a plain #123 our regex already catches). GitHub's *formal* link for closing
    // keywords (closingIssuesReferences) is GraphQL-only, not exposed via REST at all - skipped here in
    // favour of the regex, which already covers the common same-repo case without needing GraphQL.
    public async Task<IReadOnlySet<string>> GetPrReferencedIssuesAsync(string fullRepo, int prNumber, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);
        var pr = await client.PullRequest.Get(repoParts[0], repoParts[1], prNumber).ConfigureAwait(false);

        var referenced = BuildFunctions.IssueReferencePattern
            // find an issue ref in the title or body of pr
            .Matches($"{pr.Title}{Environment.NewLine}{pr.Body}")
            // get the matched value
            .Select(m => m.Groups[1].Value)
            // dedupe
            .Distinct(StringComparer.Ordinal);

        // keep only the issues that actually exist
        var issues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in referenced)
        {
            try
            {
                await client.Issue.Get(repoParts[0], repoParts[1], long.Parse(reference, CultureInfo.InvariantCulture)).ConfigureAwait(false);
                issues.Add(reference);
            }
            catch (NotFoundException)
            {
                // a #n that is not an issue in this repository
            }
        }

        return issues;
    }

    public async Task<IReadOnlySet<string>> GetPrLabelsAsync(string fullRepo, int prNumber, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);
        var pr = await client.PullRequest.Get(repoParts[0], repoParts[1], prNumber).ConfigureAwait(false);

        return pr.Labels.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlySet<string>> GetIssueLabelsAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken)
    {
        ArgumentNullException.ThrowIfNull(issueNumbers);
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var issueNumber in issueNumbers)
        {
            try
            {
                var found = await client.Issue.Labels.GetAllForIssue(repoParts[0], repoParts[1], int.Parse(issueNumber, CultureInfo.InvariantCulture)).ConfigureAwait(false);
                labels.UnionWith(found.Select(l => l.Name));
            }
            catch (NotFoundException)
            {
                // a #n that is not an issue or pull request in this repository
            }
        }

        return labels;
    }
    // github.run_number is sequential per *workflow file*, across every branch/PR it ever builds - not what
    // you want for a "build 1, 2, 3..." shown against a single PR or repeated pushes to one branch. A PR's
    // head branch (or, for a push build, the branch itself) is unique to it though, so counting this
    // workflow's runs against that branch+event gives a number that's sequential per PR/branch instead.
    //
    // Re-running a run keeps its run_id (just bumps RunAttempt) rather than creating a new entry in the
    // list, so counting *runs* would hand the rerun the exact same number as its original attempt - a
    // problem if the original attempt published a package/release before failing at a later step, since the
    // rerun would then try to republish that same version. Summing every run's RunAttempt instead counts
    // *attempts*: each individual attempt (new run or rerun) bumps this total by exactly 1 the moment it
    // starts, so reading it during that attempt always gives the next unclaimed number in a single
    // uninterrupted sequence - a rerun of build 42 becomes whatever's next (e.g. 46), not 42 again or 42.2.
    public async Task<string> GetSequentialBuildNumberAsync(string fullRepo, long runId, string branch, string eventName, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var currentRun = await client.Actions.Workflows.Runs.Get(repoParts[0], repoParts[1], runId).ConfigureAwait(false);

        var totalAttempts = 0L;
        var page = 1;
        const int pageSize = 100;
        while (true)
        {
            var response = await client.Actions.Workflows.Runs.ListByWorkflow(repoParts[0], repoParts[1], currentRun.WorkflowId,
                new WorkflowRunsRequest { Branch = branch, Event = eventName },
                new ApiOptions { PageSize = pageSize, StartPage = page }).ConfigureAwait(false);

            totalAttempts += response.WorkflowRuns.Sum(r => r.RunAttempt);
            if (response.WorkflowRuns.Count < pageSize)
            {
                break;
            }

            page++;
        }

        return totalAttempts.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<ReleaseNote>> GetReleaseNotesAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var notes = new List<ReleaseNote>();
        foreach (var issueNumber in issueNumbers)
        {
            Issue issue;
            try
            {
                issue = await client.Issue.Get(repoParts[0], repoParts[1], int.Parse(issueNumber, CultureInfo.InvariantCulture)).ConfigureAwait(false);
            }
            catch (NotFoundException)
            {
                continue;
            }

            var match = _releaseNotesSectionPattern.Match(issue.Body ?? string.Empty);
            if (match.Success)
            {
                notes.Add(new ReleaseNote
                {
                    IssueId = issueNumber,
                    IssueTitle = issue.Title,
                    IssueUrl = issue.HtmlUrl,
                    Notes = match.Groups["content"].Value.Trim(),
                });
            }
        }

        return notes;
    }

    // a draft keeps the tag name free (releases can be immutable, which reserves the name of a published one for ever), so the release is published last, once
    // everything else has worked. The release (unlike the tag itself) is what surfaces in the repo's Releases tab with rendered markdown notes.
    public async Task EnsureDraftReleaseAsync(string fullRepo, string tagName, string title, string body, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        if (await FindReleaseAsync(client, repoParts, tagName).ConfigureAwait(false) != null)
        {
            Log.Information("A GitHub release for {tag} exists already, so it is not created", tagName);
            return;
        }

        await client.Repository.Release.Create(repoParts[0], repoParts[1], new NewRelease(tagName)
        {
            Name = title,
            Body = body,
            Draft = true,
        }).ConfigureAwait(false);
    }

    public async Task PublishReleaseAsync(string fullRepo, string tagName, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var release = await FindReleaseAsync(client, repoParts, tagName).ConfigureAwait(false)
            ?? throw new ReleaseWorkflowException($"There is no GitHub release for {tagName} to publish");
        if (!release.Draft)
        {
            Log.Information("The GitHub release for {tag} is published already", tagName);
            return;
        }

        await client.Repository.Release.Edit(repoParts[0], repoParts[1], release.Id, new ReleaseUpdate { Draft = false }).ConfigureAwait(false);
    }

    public async Task EnsureReleaseAssetAsync(string fullRepo, string tagName, string assetName, Stream content, string gitHubToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var release = await FindReleaseAsync(client, repoParts, tagName).ConfigureAwait(false)
            ?? throw new ReleaseWorkflowException($"There is no GitHub release for {tagName} to attach {assetName} to");

        var assets = await client.Repository.Release.GetAllAssets(repoParts[0], repoParts[1], release.Id).ConfigureAwait(false);
        var existing = assets.FirstOrDefault(a => string.Equals(a.Name, assetName, StringComparison.Ordinal));
        if (existing != null)
        {
            if (existing.Size == content.Length)
            {
                Log.Information("{asset} is already on the release {tag}", assetName, tagName);
                return;
            }

            Log.Information("{asset} on the release {tag} is not the same size as the one to attach, so it is replaced", assetName, tagName);
            await client.Repository.Release.DeleteAsset(repoParts[0], repoParts[1], existing.Id).ConfigureAwait(false);
        }

        await client.Repository.Release.UploadAsset(release, new ReleaseAssetUpload(assetName, "application/json", content, null)).ConfigureAwait(false);
    }


    // drafts are not returned by the get-by-tag call, so the list is searched (GetAll follows every page of it)
    private static async Task<Release?> FindReleaseAsync(IGitHubClient client, string[] repoParts, string tagName)
    {
        var releases = await client.Repository.Release.GetAll(repoParts[0], repoParts[1]).ConfigureAwait(false);
        return releases.FirstOrDefault(r => string.Equals(r.TagName, tagName, StringComparison.Ordinal));
    }

    public async Task<int?> FindOpenPullRequestAsync(string fullRepo, string headBranch, string baseBranch, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var pullRequests = await client.PullRequest.GetAllForRepository(repoParts[0], repoParts[1], new PullRequestRequest
        {
            State = ItemStateFilter.Open,
            Base = baseBranch,
            Head = $"{repoParts[0]}:{headBranch}",
        }).ConfigureAwait(false);

        return pullRequests.Count == 0 ? null : pullRequests[0].Number;
    }

    public async Task<string> GetDefaultBranchAsync(string fullRepo, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        return (await client.Repository.Get(repoParts[0], repoParts[1]).ConfigureAwait(false)).DefaultBranch;
    }

    // swaps the repository's default branch - used when rolling over from a just-released release-x.x.x
    // branch to the next one, since GitHub won't let a branch be deleted while it's still the default.
    public async Task SetDefaultBranchAsync(string fullRepo, string branchName, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        await client.Repository.Edit(repoParts[0], repoParts[1], new RepositoryUpdate { Name = repoParts[1], DefaultBranch = branchName }).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<int>> GetOpenPullRequestNumbersAsync(string fullRepo, string baseBranch, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var openPullRequests = await client.PullRequest.GetAllForRepository(repoParts[0], repoParts[1],
            new PullRequestRequest { State = ItemStateFilter.Open, Base = baseBranch }).ConfigureAwait(false);

        return [.. openPullRequests.Select(p => p.Number)];
    }

    // GitHub doesn't retarget open PRs itself when their base branch is deleted - it just leaves them
    // broken ("base branch was deleted", merge blocked) until someone manually points them somewhere
    // else. Move them onto the new branch first: it's cut from the exact same commit as the one being
    // deleted, so every PR's diff still makes sense against it.
    public async Task RetargetOpenPullRequestsAsync(string fullRepo, string fromBranch, string toBranch, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var openPullRequests = await client.PullRequest.GetAllForRepository(repoParts[0], repoParts[1],
            new PullRequestRequest { State = ItemStateFilter.Open, Base = fromBranch }).ConfigureAwait(false);

        foreach (var pullRequest in openPullRequests)
        {
            await client.PullRequest.Update(repoParts[0], repoParts[1], pullRequest.Number,
                new PullRequestUpdate { Base = toBranch }).ConfigureAwait(false);
        }
    }

    public async Task<MergeOutcome> MergeBranchAsync(string fullRepo, string intoBranch, string fromBranch, string message, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        try
        {
            // the API answers 204, which Octokit gives as null, when the branch already holds everything
            var merge = await client.Repository.Merging.Create(repoParts[0], repoParts[1], new NewMerge(intoBranch, fromBranch) { CommitMessage = message }).ConfigureAwait(false);
            return merge == null ? MergeOutcome.AlreadyUpToDate : MergeOutcome.Merged;
        }
        catch (ApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            return MergeOutcome.Conflict;
        }
    }

    public async Task<bool> CreateBranchAsync(string fullRepo, string newBranch, string fromBranch, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var source = await client.Git.Reference.Get(repoParts[0], repoParts[1], $"heads/{fromBranch}").ConfigureAwait(false);
        try
        {
            await client.Git.Reference.Create(repoParts[0], repoParts[1], new NewReference($"refs/heads/{newBranch}", source.Object.Sha)).ConfigureAwait(false);
            return true;
        }
        catch (ApiValidationException)
        {
            // "Reference already exists"
            return false;
        }
    }

    public async Task<int> CreatePullRequestAsync(string fullRepo, string headBranch, string baseBranch, string title, string body, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var pullRequest = await client.PullRequest.Create(repoParts[0], repoParts[1], new NewPullRequest(title, headBranch, baseBranch) { Body = body }).ConfigureAwait(false);
        return pullRequest.Number;
    }

    public async Task ApprovePullRequestAsync(string fullRepo, int prNumber, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        await client.PullRequest.Review.Create(repoParts[0], repoParts[1], prNumber, new PullRequestReviewCreate { Event = PullRequestReviewEvent.Approve }).ConfigureAwait(false);
    }

    public async Task<string> GetPullRequestHeadCommitAsync(string fullRepo, int prNumber, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var pr = await this._clients.Create(gitHubToken).PullRequest.Get(repoParts[0], repoParts[1], prNumber).ConfigureAwait(false);
        return pr.Head.Sha;
    }

    public async Task<string> CreateCheckRunAsync(string fullRepo, string commit, string name, string title, string summary, string text, CheckRunConclusion conclusion, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var run = new NewCheckRun(name, commit)
        {
            Status = CheckStatus.Completed,
            Conclusion = conclusion switch
            {
                CheckRunConclusion.Success => CheckConclusion.Success,
                CheckRunConclusion.Failure => CheckConclusion.Failure,
                _ => CheckConclusion.Neutral,
            },
            CompletedAt = DateTimeOffset.UtcNow,
            Output = new NewCheckRunOutput(title, summary) { Text = text },
        };

        var created = await this._clients.Create(gitHubToken).Check.Run.Create(repoParts[0], repoParts[1], run).ConfigureAwait(false);
        return created.HtmlUrl;
    }

    public async Task UpsertPrCommentAsync(string fullRepo, int prNumber, string body, string gitHubToken)
    {
        var repoParts = fullRepo.Split('/');
        var client = this._clients.Create(gitHubToken);

        var taggedBody = $"{PrCommentMarker}{Environment.NewLine}{body}";

        var comments = await client.Issue.Comment.GetAllForIssue(repoParts[0], repoParts[1], prNumber).ConfigureAwait(false);
        var existing = comments.FirstOrDefault(c => c.Body.Contains(PrCommentMarker, StringComparison.Ordinal));

        if (existing != null)
        {
            await client.Issue.Comment.Update(repoParts[0], repoParts[1], existing.Id, taggedBody).ConfigureAwait(false);
        }
        else
        {
            await client.Issue.Comment.Create(repoParts[0], repoParts[1], prNumber, taggedBody).ConfigureAwait(false);
        }
    }
}
