using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Playbook.Cli;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// In-memory IGitClient double - never shells out to real git. Records calls made via the *Calls
/// lists so a test can assert on them; everything else returns empty/default canned data unless a
/// test overrides the Repository/RemoteBranchExistsResult/etc. properties first.
///
/// Also a tiny stateful remote, so a sequence of builds can chain the way real ones do: tags created by
/// <see cref="CreateTag"/> are readable afterwards (<see cref="GetTagMessage"/>, <see cref="GetTagRefs"/>,
/// <see cref="GetTagsMergedInto"/>), a push of a branch refspec creates that remote branch, and
/// <see cref="DeleteRemoteRef"/> removes tags and branches. Seed the same state up front with
/// <see cref="SeedTag"/> and <see cref="RemoteBranches"/>.
/// </summary>
public sealed class FakeGitClient : IGitClient
{
    private readonly List<(string Key, string Value)> _configCalls = [];
    private readonly List<string> _deleteRemoteRefCalls = [];
    private readonly List<string> _fetchCalls = [];
    private readonly List<(string RefSpec, bool Force)> _pushCalls = [];
    private readonly List<(string Name, string Message, string? Target)> _tagCalls = [];

    // every tag known to the fake remote: seeded, or created by CreateTag
    private readonly Dictionary<string, string> _tags = [];
    private readonly Dictionary<string, string> _tagTargets = [];
    public IReadOnlyCollection<(string Key, string Value)> ConfigCalls => this._configCalls;
    public IReadOnlyCollection<string> FetchCalls => this._fetchCalls;
    public IReadOnlyCollection<(string Name, string Message, string? Target)> TagCalls => this._tagCalls;
    public IReadOnlyCollection<(string RefSpec, bool Force)> PushCalls => this._pushCalls;
    public IReadOnlyCollection<string> DeleteRemoteRefCalls => this._deleteRemoteRefCalls;

    public GitRepository Repository { get; set; } = new(
        protocol: null,
        endpoint: "example.com",
        identifier: "test/repo",
        branch: "main",
        localDirectory: (AbsolutePath)"/tmp/fake-repo",
        head: "0000000000000000000000000000000000000000",
        commit: "0000000000000000000000000000000000000000",
        tags: [],
        remoteName: "origin",
        remoteBranch: "main");

    public bool RemoteBranchExistsResult { get; set; } = true;
    public IReadOnlyCollection<string> TagsMergedInto { get; set; } = [];
    public IReadOnlyCollection<string> TagRefs { get; set; } = [];
    public IReadOnlyCollection<string> ChangedFiles { get; set; } = [];
    public IReadOnlyCollection<string> CommitMessages { get; set; } = [];
    public IReadOnlyCollection<string> RemoteBranches { get; set; } = [];
    public IDictionary<string, string> TagMessages { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Which pushes the remote refuses, by refspec; a refused push throws as git does and changes nothing on the remote.</summary>
    public Func<string, bool>? RejectPush { get; set; }

    /// <summary>Failures to inject, see <see cref="FaultPlan"/>.</summary>
    public FaultPlan Faults { get; } = new();

    public string CurrentCommit { get; set; } = "0000000000000000000000000000000000000000";

    /// <summary>What <see cref="IsAncestor"/> says: true unless a test makes the base branch run ahead of the release branch (false), or git unable to tell (null).</summary>
    public bool? AncestorResult { get; set; } = true;
    public IReadOnlyCollection<GitCommit> Commits { get; set; } = [];

    public void SetConfig(string key, string value)
    {
        this._configCalls.Add((key, value));
        FakeLog.Did("git", $"config {key}");
    }

    public void Fetch(string refSpec)
    {
        this._fetchCalls.Add(refSpec);
        FakeLog.Did("git", $"fetch {refSpec}");
    }

    public IReadOnlyCollection<string> GetTagsMergedInto(string branch) => this.TagsMergedInto.Union(this._tags.Keys, StringComparer.Ordinal).ToArray();

    public IReadOnlyCollection<string> GetTagRefs(string pattern) =>
        this.TagRefs.Concat(this._tags.Keys.Where(t => Matches(pattern, t)).Select(t => $"refs/tags/{t}")).Distinct(StringComparer.Ordinal).ToArray();

    public IReadOnlyCollection<string> GetChangedFiles(AbsolutePath repoDir, string range) => this.ChangedFiles;

    public IReadOnlyCollection<string> GetCommitMessages(AbsolutePath repoDir, string range) => this.CommitMessages;

    public GitRepository GetRepository(AbsolutePath repoDir) => this.Repository;

    public bool RemoteBranchExists(AbsolutePath repoDir, string branch) => this.RemoteBranchExistsResult;

    public IReadOnlyCollection<string> GetRemoteBranches(string pattern) => this.RemoteBranches.Where(b => Matches(pattern, b)).ToArray();

    public string? GetTagMessage(string tag) => (this.TagMessages.TryGetValue(tag, out var message) ? message : null) ?? this._tags.GetValueOrDefault(tag);

    public bool? IsAncestor(string ancestor, string descendant) => this.AncestorResult;

    public string GetCurrentCommit() => this.CurrentCommit;

    public IReadOnlyCollection<GitCommit> GetCommits(string range) => this.Commits;

    public void CreateTag(string name, string message, string? target = null)
    {
        this.Faults.Trip($"git tag {name}");
        this._tagCalls.Add((name, message, target));
        this._tags[name] = message;
        this._tagTargets[name] = target ?? this.CurrentCommit;
        FakeLog.Did("git", $"tag {name}");
    }

    public void Push(string refSpec, bool force = false)
    {
        ArgumentNullException.ThrowIfNull(refSpec);
        this.Faults.Trip($"git push {refSpec}");
        if (this.RejectPush?.Invoke(refSpec) == true)
        {
            FakeLog.Did("git", $"push {refSpec} REJECTED");
            throw new InvalidOperationException($"! [remote rejected] {refSpec}");
        }

        this._pushCalls.Add((refSpec, force));
        FakeLog.Did("git", $"push {refSpec}{(force ? " (force)" : string.Empty)}");

        // a branch refspec (`origin/main:refs/heads/release-1.2.0`, `HEAD:refs/heads/...`) creates the remote branch
        const string headsPrefix = "refs/heads/";
        var index = refSpec.IndexOf(headsPrefix, StringComparison.Ordinal);
        if (index >= 0)
        {
            this.RemoteBranches = this.RemoteBranches.Append(refSpec[(index + headsPrefix.Length)..]).Distinct(StringComparer.Ordinal).ToArray();
        }
    }

    public string? GetRemoteTagTarget(string tag) => this._tags.ContainsKey(tag) ? this._tagTargets.GetValueOrDefault(tag, this.CurrentCommit) : null;

    public bool RemoteRefExists(string name) => this._tags.ContainsKey(name) || this.RemoteBranches.Contains(name, StringComparer.Ordinal);

    public void DeleteRemoteRef(string name)
    {
        this.Faults.Trip($"git delete {name}");
        this._deleteRemoteRefCalls.Add(name);
        FakeLog.Did("git", $"delete remote ref {name}");
        this._tags.Remove(name);
        this.RemoteBranches = this.RemoteBranches.Where(b => !string.Equals(b, name, StringComparison.Ordinal)).ToArray();
    }

    /// <summary>Adds a tag to the fake remote, with an optional annotated message.</summary>
    public void SeedTag(string name, string message = "", string? target = null)
    {
        this._tags[name] = message;
        if (target != null)
        {
            this._tagTargets[name] = target;
        }
    }

    // the glob patterns git takes here only ever use `*`
    private static bool Matches(string pattern, string value) =>
        Regex.IsMatch(value, $"^{Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal)}$", RegexOptions.None, TimeSpan.FromSeconds(1));
}
