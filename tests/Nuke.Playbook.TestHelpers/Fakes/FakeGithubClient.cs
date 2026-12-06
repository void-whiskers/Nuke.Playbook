using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Cli;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// In-memory IGithubClient double - never touches the network. Reads return the canned values below
/// (empty unless a test sets them); writes are recorded in the *Calls lists for assertions.
/// </summary>
public sealed class FakeGithubClient : IGithubClient
{
    private readonly List<(string Tag, string Title, string Body)> _createReleaseCalls = [];
    private readonly HashSet<string> _publishedReleases = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Tag, string Name), string> _releaseAssets = [];
    private readonly List<(string Tag, string Name)> _attachCalls = [];
    private readonly List<IReadOnlySet<string>> _issueLabelRequests = [];

    private readonly List<IReadOnlySet<string>> _releaseNoteRequests = [];
    private readonly List<(string From, string To)> _retargetCalls = [];
    private readonly List<string> _setDefaultBranchCalls = [];
    private readonly List<(string Into, string From, string Message, string Token)> _mergeCalls = [];
    private readonly List<(string Branch, string From, string Token)> _createBranchCalls = [];
    private readonly List<(int Number, string Head, string Base, string Title, string Body, string Token)> _createPullRequestCalls = [];
    private readonly List<(int Number, string Token)> _approveCalls = [];
    private readonly List<(int PrNumber, string Body)> _upsertCommentCalls = [];
    private readonly List<(string Commit, string Name, string Title, string Summary, string Text, CheckRunConclusion Conclusion)> _checkRuns = [];
    public IReadOnlySet<string> PrReferencedIssues { get; set; } = new HashSet<string>(StringComparer.Ordinal);
    public IReadOnlySet<string> PrLabels { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The repository's default branch; <see cref="SetDefaultBranchAsync"/> changes it.</summary>
    /// <summary>Failures to inject, see <see cref="FaultPlan"/>.</summary>
    public FaultPlan Faults { get; } = new();

    /// <summary>The labels of the issues and pull requests, by number.</summary>
    public IDictionary<string, string[]> IssueLabels { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal);

    /// <summary>The issues the build asked for labels of, one entry per request.</summary>
    public IReadOnlyList<IReadOnlySet<string>> IssueLabelRequests => this._issueLabelRequests;

    public string DefaultBranch { get; set; } = "main";

    public string SequentialBuildNumber { get; set; } = "1";

    /// <summary>The release notes the issues have, by issue: only the notes of the issues asked for are returned, as the real client does.</summary>
    public IReadOnlyList<ReleaseNote> ReleaseNotes { get; set; } = [];

    /// <summary>The issues the build asked for release notes of, one entry per request.</summary>
    public IReadOnlyList<IReadOnlySet<string>> ReleaseNoteRequests => this._releaseNoteRequests;

    /// <summary>Makes creating a release fail, as the GitHub API does when it is unavailable.</summary>
    public Exception? CreateReleaseFailure { get; set; }

    public IReadOnlyCollection<(string Tag, string Title, string Body)> CreateReleaseCalls => this._createReleaseCalls;
    /// <summary>The assets of the releases, by tag and asset name, with their content.</summary>
    public IReadOnlyDictionary<(string Tag, string Name), string> ReleaseAssets => this._releaseAssets;

    /// <summary>Each asset that was really attached (not one that was there already), in order.</summary>
    public IReadOnlyList<(string Tag, string Name)> AttachCalls => this._attachCalls;

    /// <summary>The tags whose GitHub release has been published; a release is a draft until it is.</summary>
    public IReadOnlyCollection<string> PublishedReleases => this._publishedReleases;

    public IReadOnlyCollection<string> SetDefaultBranchCalls => this._setDefaultBranchCalls;
    /// <summary>The numbers of the open pull requests, by the branch they are based on. A retarget moves them to the new base, as GitHub does.</summary>
    public IDictionary<string, List<int>> OpenPullRequests { get; } = new Dictionary<string, List<int>>(StringComparer.Ordinal);

    public IReadOnlyCollection<(string From, string To)> RetargetCalls => this._retargetCalls;
    public IReadOnlyCollection<(int PrNumber, string Body)> UpsertCommentCalls => this._upsertCommentCalls;

    /// <summary>What merging a branch comes to; <see cref="MergeOutcome.Merged"/> unless a test says otherwise.</summary>
    public MergeOutcome MergeResult { get; set; } = MergeOutcome.Merged;

    /// <summary>Makes approving a pull request fail, as it does when the repository does not let Actions approve.</summary>
    public Exception? ApproveFailure { get; set; }

    public IReadOnlyCollection<(string Into, string From, string Message, string Token)> MergeCalls => this._mergeCalls;
    public IReadOnlyCollection<(string Branch, string From, string Token)> CreateBranchCalls => this._createBranchCalls;
    public IReadOnlyCollection<(int Number, string Head, string Base, string Title, string Body, string Token)> CreatePullRequestCalls => this._createPullRequestCalls;
    public IReadOnlyCollection<(int Number, string Token)> ApproveCalls => this._approveCalls;

    public Task<IReadOnlySet<string>> GetPrReferencedIssuesAsync(string fullRepo, int prNumber, string gitHubToken) =>
        Task.FromResult(this.PrReferencedIssues);

    public Task<IReadOnlySet<string>> GetPrLabelsAsync(string fullRepo, int prNumber, string gitHubToken) =>
        Task.FromResult(this.PrLabels);

    public Task<IReadOnlySet<string>> GetIssueLabelsAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken)
    {
        ArgumentNullException.ThrowIfNull(issueNumbers);
        this._issueLabelRequests.Add(issueNumbers);
        return Task.FromResult<IReadOnlySet<string>>(this.IssueLabels.Where(i => issueNumbers.Contains(i.Key)).SelectMany(i => i.Value).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    public Task<string> GetSequentialBuildNumberAsync(string fullRepo, long runId, string branch, string eventName, string gitHubToken) =>
        Task.FromResult(this.SequentialBuildNumber);

    public Task<IReadOnlyList<ReleaseNote>> GetReleaseNotesAsync(string fullRepo, IReadOnlySet<string> issueNumbers, string gitHubToken)
    {
        ArgumentNullException.ThrowIfNull(issueNumbers);
        this._releaseNoteRequests.Add(issueNumbers);
        return Task.FromResult<IReadOnlyList<ReleaseNote>>(this.ReleaseNotes.Where(n => issueNumbers.Contains(n.IssueId)).ToArray());
    }

    public Task EnsureDraftReleaseAsync(string fullRepo, string tagName, string title, string body, string gitHubToken)
    {
        this.Faults.Trip($"github create release {tagName}");
        if (this.CreateReleaseFailure != null)
        {
            FakeLog.Did("github", $"create release {tagName} FAILED");
            throw this.CreateReleaseFailure;
        }

        // a tag that has a release already (draft or published) needs nothing
        if (this._createReleaseCalls.Any(call => string.Equals(call.Tag, tagName, StringComparison.Ordinal)))
        {
            FakeLog.Did("github", $"create release {tagName}: it exists already");
            return Task.CompletedTask;
        }

        this._createReleaseCalls.Add((tagName, title, body));
        FakeLog.Did("github", $"create release {tagName}");
        return Task.CompletedTask;
    }

    public async Task EnsureReleaseAssetAsync(string fullRepo, string tagName, string assetName, Stream content, string gitHubToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        this.Faults.Trip($"github attach {assetName}");
        if (!this._createReleaseCalls.Any(call => string.Equals(call.Tag, tagName, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"There is no release for {tagName} to attach {assetName} to");
        }

        using var reader = new StreamReader(content);
        var text = await reader.ReadToEndAsync().ConfigureAwait(false);
        if (this._releaseAssets.TryGetValue((tagName, assetName), out var existing) && existing.Length == text.Length)
        {
            FakeLog.Did("github", $"attach {assetName} to {tagName}: it is there already");
            return;
        }

        this._releaseAssets[(tagName, assetName)] = text;
        this._attachCalls.Add((tagName, assetName));
        FakeLog.Did("github", $"attach {assetName} to {tagName}");
    }

    public Task PublishReleaseAsync(string fullRepo, string tagName, string gitHubToken)
    {
        this.Faults.Trip($"github publish release {tagName}");
        if (!this._createReleaseCalls.Any(call => string.Equals(call.Tag, tagName, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"There is no release for {tagName} to publish");
        }

        if (this._publishedReleases.Add(tagName))
        {
            FakeLog.Did("github", $"publish release {tagName}");
        }

        return Task.CompletedTask;
    }

    public Task<int?> FindOpenPullRequestAsync(string fullRepo, string headBranch, string baseBranch, string gitHubToken)
    {
        var found = this._createPullRequestCalls.FirstOrDefault(c => string.Equals(c.Head, headBranch, StringComparison.Ordinal) && string.Equals(c.Base, baseBranch, StringComparison.Ordinal));
        return Task.FromResult<int?>(found == default ? null : found.Number);
    }

    public Task<string> GetDefaultBranchAsync(string fullRepo, string gitHubToken) => Task.FromResult(this.DefaultBranch);

    public Task SetDefaultBranchAsync(string fullRepo, string branchName, string gitHubToken)
    {
        this.Faults.Trip($"github set default {branchName}");
        this._setDefaultBranchCalls.Add(branchName);
        FakeLog.Did("github", $"set default branch {branchName}");
        this.DefaultBranch = branchName;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<int>> GetOpenPullRequestNumbersAsync(string fullRepo, string baseBranch, string gitHubToken) =>
        Task.FromResult<IReadOnlyList<int>>(this.OpenPullRequests.TryGetValue(baseBranch, out var numbers) ? [.. numbers] : []);

    public Task RetargetOpenPullRequestsAsync(string fullRepo, string fromBranch, string toBranch, string gitHubToken)
    {
        this.Faults.Trip($"github retarget {fromBranch}");
        this._retargetCalls.Add((fromBranch, toBranch));
        if (this.OpenPullRequests.TryGetValue(fromBranch, out var moved))
        {
            this.OpenPullRequests.Remove(fromBranch);
            this.OpenPullRequests.TryAdd(toBranch, []);
            this.OpenPullRequests[toBranch].AddRange(moved);
        }

        FakeLog.Did("github", $"retarget open pull requests {fromBranch} to {toBranch}");
        return Task.CompletedTask;
    }

    public Task<MergeOutcome> MergeBranchAsync(string fullRepo, string intoBranch, string fromBranch, string message, string gitHubToken)
    {
        this.Faults.Trip($"github merge {fromBranch} into {intoBranch}");
        this._mergeCalls.Add((intoBranch, fromBranch, message, gitHubToken));
        FakeLog.Did("github", $"merge {fromBranch} into {intoBranch}: {this.MergeResult}");
        return Task.FromResult(this.MergeResult);
    }

    public Task<bool> CreateBranchAsync(string fullRepo, string newBranch, string fromBranch, string gitHubToken)
    {
        this.Faults.Trip($"github create branch {newBranch}");
        this._createBranchCalls.Add((newBranch, fromBranch, gitHubToken));
        FakeLog.Did("github", $"create branch {newBranch} from {fromBranch}");
        return Task.FromResult(true);
    }

    public Task<int> CreatePullRequestAsync(string fullRepo, string headBranch, string baseBranch, string title, string body, string gitHubToken)
    {
        this.Faults.Trip($"github open pull request {headBranch}");
        var number = 900 + this._createPullRequestCalls.Count;
        this._createPullRequestCalls.Add((number, headBranch, baseBranch, title, body, gitHubToken));
        FakeLog.Did("github", $"open pull request {number} from {headBranch} into {baseBranch}");
        return Task.FromResult(number);
    }

    public Task ApprovePullRequestAsync(string fullRepo, int prNumber, string gitHubToken)
    {
        this.Faults.Trip($"github approve {prNumber}");
        if (this.ApproveFailure != null)
        {
            return Task.FromException(this.ApproveFailure);
        }

        this._approveCalls.Add((prNumber, gitHubToken));
        FakeLog.Did("github", $"approve pull request {prNumber}");
        return Task.CompletedTask;
    }

    /// <summary>The commit a pull request is at, as <see cref="GetPullRequestHeadCommitAsync"/> says (the same for every pull request).</summary>
    public string PullRequestHeadCommit { get; set; } = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>The check runs made: the commit, the name, the title, the summary, the text and how it ended.</summary>
    public IReadOnlyCollection<(string Commit, string Name, string Title, string Summary, string Text, CheckRunConclusion Conclusion)> CheckRuns => this._checkRuns;

    /// <summary>When set, making a check run fails with it (a token that may not write checks).</summary>
    public Exception? CheckRunFailure { get; set; }

    public Task<string> GetPullRequestHeadCommitAsync(string fullRepo, int prNumber, string gitHubToken) => Task.FromResult(this.PullRequestHeadCommit);

    public Task<string> CreateCheckRunAsync(string fullRepo, string commit, string name, string title, string summary, string text, CheckRunConclusion conclusion, string gitHubToken)
    {
        if (this.CheckRunFailure != null)
        {
            return Task.FromException<string>(this.CheckRunFailure);
        }

        this._checkRuns.Add((commit, name, title, summary, text, conclusion));
        FakeLog.Did("github", $"check run {name}");
        return Task.FromResult($"https://github.com/{fullRepo}/runs/{this._checkRuns.Count}");
    }

    public Task UpsertPrCommentAsync(string fullRepo, int prNumber, string body, string gitHubToken)
    {
        this.Faults.Trip($"github comment {prNumber}");
        this._upsertCommentCalls.Add((prNumber, body));
        FakeLog.Did("github", $"comment on pull request {prNumber}");
        return Task.CompletedTask;
    }
}
