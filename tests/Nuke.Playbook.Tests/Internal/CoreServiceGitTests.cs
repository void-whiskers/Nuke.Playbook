using System.Collections.Immutable;
using System.IO.Abstractions;
using AwesomeAssertions;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Internal;
using Nuke.Playbook.Internal.Retry;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using SimpleInjector;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Internal;

// the release/hotfix/workflow methods are all git (and GitHub) side effects, so these assert on the
// calls made against FakeGitClient. Ci is left null on FakeBuildEnvironment (a local build), which skips the
// GitHub/Azure branches.
public sealed class CoreServiceGitTests : IDisposable
{
    private readonly FakeBuildContext _buildContext = new();
    private readonly Container _container = new();

    private readonly FakeBuildEnvironment _environment = new();
    private readonly FileRegistry _fileRegistry = new(new FileSystem());
    private readonly FakeGitClient _git = new();
    private readonly FakeGithubClient _github = new();

    public void Dispose()
    {
        this._fileRegistry.Dispose();
        this._container.Dispose();
    }

    private CoreService CreateService() =>
        new(this._environment, this._buildContext, new BuildComponentRegistry(this._container), this._fileRegistry, this._git, new FileSystem(), this._github, new TransientRetryPolicy(TimeProvider.System));

    private void SetVersion(Version original, Version? updated, BuildType buildType) =>
        this._buildContext.SetBuildVersion(new VersionSet { Original = original, Updated = updated }, buildType);

    // the state boot leaves behind: no build items, release notes prepared
    private void HaveReleaseNotes()
    {
        this._buildContext.SetBuildItemsCollection(ImmutableArray<VersionedBuildItem>.Empty);
        this._buildContext.SetReleaseNotes(new ReleaseNotesSummary { Components = [], Notes = [] });
    }

    [Fact]
    public void ReleaseHotFix_WhenBranchMissing_PushesItFromBaseBranch()
    {
        this.SetVersion(new Version(1, 2), new Version(1, 2, 1), BuildType.HotFixBump);

        this.CreateService().ReleaseHotFix();

        this._git.PushCalls.Should().ContainSingle().Which.Should().Be(("origin/main:refs/heads/release-1.2.1", false));
    }

    [Fact]
    public void ReleaseHotFix_WhenBranchAlreadyExists_DoesNothing()
    {
        this.SetVersion(new Version(1, 2), new Version(1, 2, 1), BuildType.HotFixBump);
        this._git.RemoteBranches = ["release-1.2.1"];

        this.CreateService().ReleaseHotFix();

        this._git.PushCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task ReleaseMajor_WithOneReleaseBranch_CutsTheNextFromIt()
    {
        this.SetVersion(new Version(1, 5), new Version(2), BuildType.MajorBump);
        this._git.RemoteBranches = ["release-1.5.0"];

        await this.CreateService().ReleaseMajorAsync();

        this._git.FetchCalls.Should().BeEquivalentTo(["main", "release-1.5.0"], "the base branch is fetched to check the release branch has everything on it");
        this._git.PushCalls.Should().ContainSingle().Which.Should().Be(("origin/release-1.5.0:refs/heads/release-2.0.0", false));
    }

    [Fact]
    public async Task ReleaseMajor_WithAHotfixBranchOpen_ThrowsNamingItAndPushesNothing()
    {
        this.SetVersion(new Version(1, 5), new Version(2), BuildType.MajorBump);
        this._git.RemoteBranches = ["release-1.5.0", "release-1.4.1"];

        var act = () => this.CreateService().ReleaseMajorAsync();

        (await act.Should().ThrowAsync<ReleaseWorkflowException>()).Which.Message.Should().Contain("release-1.4.1");
        this._git.PushCalls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task ReleaseMajor_WhenTheReleaseBranchCannotBeShownToHaveTheBaseBranch_ThrowsAndPushesNothing(bool? ancestor)
    {
        this.SetVersion(new Version(1, 5), new Version(2), BuildType.MajorBump);
        this._git.RemoteBranches = ["release-1.5.0"];
        this._git.AncestorResult = ancestor;

        var act = () => this.CreateService().ReleaseMajorAsync();

        await act.Should().ThrowAsync<ReleaseWorkflowException>();
        this._git.PushCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task ReleaseMajor_WhenTheNextBranchIsAlreadyCurrent_DoesNothing()
    {
        this.SetVersion(new Version(1, 5), new Version(2), BuildType.MajorBump);
        this._git.RemoteBranches = ["release-2.0.0"];

        await this.CreateService().ReleaseMajorAsync();

        this._git.FetchCalls.Should().BeEmpty();
        this._git.PushCalls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ReleaseMajor_WithoutExactlyOneReleaseBranch_Throws(int branchCount)
    {
        this.SetVersion(new Version(1, 5), new Version(2), BuildType.MajorBump);
        this._git.RemoteBranches = Enumerable.Range(0, branchCount).Select(i => $"release-1.{i}.0").ToArray();

        var act = () => this.CreateService().ReleaseMajorAsync();

        await act.Should().ThrowAsync<Exception>();
        this._git.PushCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task RunWorkflowTasks_WithoutReleaseNotes_Throws()
    {
        var act = () => this.CreateService().RunWorkflowTasksAsync();

        await act.Should().ThrowAsync<Exception>().WithMessage("*release notes*");
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingReleaseCandidate_RecordsTheComponentVersionsTag()
    {
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3, 0, "rc", "5"), BuildType.ReleaseCandidate);

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.TagCalls.Should().ContainSingle().Which.Name.Should().Be("1.3.0-components");
        this._git.PushCalls.Should().ContainSingle().Which.Should().Be(("1.3.0-components", true));
    }

    [Fact]
    public async Task RunWorkflowTasks_FailingReleaseCandidate_TouchesNothing()
    {
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3, 0, "rc", "5"), BuildType.ReleaseCandidate);
        this._environment.IsSucceeding = false;

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.TagCalls.Should().BeEmpty();
        this._git.PushCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingRelease_TagsThePushesAndCleansUp()
    {
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3), BuildType.Release);

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.TagCalls.Select(t => t.Name).Should().Equal("component-versions", "1.3.0");
        this._git.PushCalls.Should().Equal(("component-versions", true), ("1.3.0", false));
        this._git.DeleteRemoteRefCalls.Should().Equal("1.3.0-components", "vnext-1.3.0");
    }

    private void ReleasingOnGitHub()
    {
        this.HaveReleaseNotes();
        this._environment.Ci = new GitHubCiHost("acme/lib", 1, "main", null, null, null, "ci-token", "https://example.com/run");
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingMinorRelease_CutsTheNextReleaseBranchHandsOverTheDefaultAndDeletesTheMergedOne()
    {
        this.ReleasingOnGitHub();
        this.SetVersion(new Version(1, 0), new Version(1, 1), BuildType.Release);
        this._git.RemoteBranches = ["release-1.1.0"];
        this._github.DefaultBranch = "release-1.1.0";

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.PushCalls.Should().Contain(("HEAD:refs/heads/release-1.2.0", false));
        this._github.SetDefaultBranchCalls.Should().Equal("release-1.2.0");
        this._git.DeleteRemoteRefCalls.Should().Contain("release-1.1.0");
        this._github.CreateReleaseCalls.Should().ContainSingle().Which.Tag.Should().Be("1.1.0");
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingHotFixRelease_WhenTheNextReleaseBranchIsAlreadyOpenAndDefault_OnlyDeletesTheHotFixBranch()
    {
        this.ReleasingOnGitHub();
        this.SetVersion(new Version(1, 1), new Version(1, 1, 1), BuildType.Release);
        this._git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        this._github.DefaultBranch = "release-1.2.0";

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.PushCalls.Should().NotContain(p => p.RefSpec.StartsWith("HEAD:", StringComparison.Ordinal));
        this._github.SetDefaultBranchCalls.Should().BeEmpty();
        this._git.DeleteRemoteRefCalls.Should().Contain("release-1.1.1");
        this._git.RemoteBranches.Should().BeEquivalentTo(["release-1.2.0"]);
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingRelease_WhenTheNextBranchExistsButIsNotTheDefault_OnlyHandsOverTheDefault()
    {
        this.ReleasingOnGitHub();
        this.SetVersion(new Version(1, 1), new Version(1, 1, 1), BuildType.Release);
        this._git.RemoteBranches = ["release-1.2.0", "release-1.1.1"];
        this._github.DefaultBranch = "release-1.1.1";

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.PushCalls.Should().NotContain(p => p.RefSpec.StartsWith("HEAD:", StringComparison.Ordinal));
        this._github.SetDefaultBranchCalls.Should().Equal("release-1.2.0");
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingVersioningPullRequest_ReplacesTheVnextTag()
    {
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3), BuildType.VersioningPullRequest);
        this._git.TagRefs = ["refs/tags/vnext-1.2.0"];

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.DeleteRemoteRefCalls.Should().ContainSingle().Which.Should().Be("vnext-1.2.0");
        this._git.TagCalls.Should().ContainSingle().Which.Should().Match<(string Name, string Message, string? Target)>(t =>
            t.Name == "vnext-1.3.0" && t.Target == "origin/main");
        this._git.PushCalls.Should().ContainSingle().Which.Should().Be(("vnext-1.3.0", false));
    }

    [Fact]
    public async Task RunWorkflowTasks_PlainPullRequest_TouchesNothing()
    {
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3, 0, "pr", "7"), BuildType.PullRequest);

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.TagCalls.Should().BeEmpty();
        this._git.PushCalls.Should().BeEmpty();
        this._git.DeleteRemoteRefCalls.Should().BeEmpty();
    }

    // ---- Azure DevOps: the git work is the same, the host-side work (GitHub's API) is not done yet --------------------------------

    private void OnAzure() => this._environment.Ci = new AzureCiHost(null, null, null, 1);

    [Fact]
    public async Task ReleaseMajor_OnAzure_CutsTheBranchButLeavesTheDefaultBranchAndPullRequestsAlone()
    {
        this.OnAzure();
        this.SetVersion(new Version(1, 5), new Version(2), BuildType.MajorBump);
        this._git.RemoteBranches = ["release-1.5.0"];

        await this.CreateService().ReleaseMajorAsync();

        this._git.PushCalls.Should().ContainSingle().Which.Should().Be(("origin/release-1.5.0:refs/heads/release-2.0.0", false));
        this._github.SetDefaultBranchCalls.Should().BeEmpty();
        this._github.RetargetCalls.Should().BeEmpty();
        this._git.DeleteRemoteRefCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task RunWorkflowTasks_SucceedingRelease_OnAzure_TagsAndPushesButCreatesNoGithubRelease()
    {
        this.OnAzure();
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3), BuildType.Release);

        await this.CreateService().RunWorkflowTasksAsync();

        this._git.TagCalls.Select(t => t.Name).Should().Equal("component-versions", "1.3.0");
        this._github.CreateReleaseCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Cleanup_ForAPullRequestOnAzure_PostsNoComment()
    {
        this.OnAzure();
        this.HaveReleaseNotes();
        this.SetVersion(new Version(1, 2), new Version(1, 3, 0, "pr", "7"), BuildType.PullRequest);
        this._buildContext.SetPrInfo(new PrInfo("feat/x", "release-1.3.0", "7", "1", new HashSet<string>(StringComparer.Ordinal)));

        await this.CreateService().CleanupAsync();

        this._github.UpsertCommentCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Cleanup_ForAPullRequestOnGitHub_PostsTheResultsAsAComment()
    {
        this.HaveReleaseNotes();
        this._environment.Ci = new GitHubCiHost("acme/lib", 1, "7/merge", "feat/x", "release-1.3.0", 7, "ci-token", "https://example.com/run");
        this.SetVersion(new Version(1, 2), new Version(1, 3, 0, "pr", "7"), BuildType.PullRequest);
        this._buildContext.SetPrInfo(new PrInfo("feat/x", "release-1.3.0", "7", "1", new HashSet<string>(StringComparer.Ordinal)));

        await this.CreateService().CleanupAsync();

        this._github.UpsertCommentCalls.Should().ContainSingle().Which.PrNumber.Should().Be(7);
    }
}
