using AwesomeAssertions;
using Nuke.Playbook.Cli.Internal;

namespace Nuke.Playbook.Tests.Cli;

// contract tests: the real GitClient against a real (local) repository and bare remote, so the command
// sequences the release workflow depends on are specified. FakeGitClient mirrors this behaviour for the
// other suites.
public sealed class GitClientTests : IDisposable
{
    private readonly GitClient _client;
    private readonly GitSandbox _git = new();

    public GitClientTests()
    {
        this._client = new GitClient(this._git.WorkPath);
    }

    public void Dispose() => this._git.Dispose();

    [Fact]
    public void GetCurrentCommit_IsTheCommitHeadPointsAt()
    {
        var head = this._git.Commit("a.txt", "second");

        this._client.GetCurrentCommit().Should().Be(head);
    }

    [Fact]
    public void SetConfig_IsScopedToTheRepository()
    {
        this._client.SetConfig("user.name", "github-actions[bot]");

        this._git.Git("config --local user.name").Should().Be("github-actions[bot]");
    }

    [Fact]
    public void CreateTag_MakesAnAnnotatedTagAtHeadWithTheMessage()
    {
        this._client.CreateTag("v1.0.0", "release");

        this._git.Git("cat-file -t v1.0.0").Should().Be("tag");
        this._git.Git("rev-parse v1.0.0^{commit}").Should().Be(this._git.Git("rev-parse HEAD"));
        this._client.GetTagMessage("v1.0.0").Should().Be("release");
    }

    [Fact]
    public void CreateTag_WithAMessageContainingSpaces_KeepsTheWholeMessage()
    {
        this._client.CreateTag("v1.0.0", "Release 1.0.0 of Lib");

        this._client.GetTagMessage("v1.0.0").Should().Be("Release 1.0.0 of Lib");
    }

    // an argument can be 128 KiB at most on Linux, which is less than what the JSON of the tags can grow to
    [Fact]
    public void CreateTag_WithAMessageLargerThanAnArgumentCanBe_KeepsAllOfIt()
    {
        var message = string.Join('\n', Enumerable.Range(1, 6000).Select(i => $"  \"line{i}\": \"{new string('x', 60)}\","));
        message.Length.Should().BeGreaterThan(300_000);

        this._client.CreateTag("v1.0.0", message);

        this._client.GetTagMessage("v1.0.0").Should().Be(message);
    }

    [Fact]
    public void CreateTag_KeepsALineThatStartsWithAHashAndRunsOfBlankLines_AsTheyAre()
    {
        const string message = "{\n# not a comment\n\n\n\"a\": 1  \n}";

        this._client.CreateTag("v1.0.0", message);

        this._client.GetTagMessage("v1.0.0").Should().Be(message);
    }

    [Fact]
    public void CreateTag_WithATarget_TagsThatCommitInsteadOfHead()
    {
        var first = this._git.Git("rev-parse HEAD");
        this._git.Commit("a.txt", "second");

        this._client.CreateTag("v1.0.0", "release", first);

        this._git.Git("rev-parse v1.0.0^{commit}").Should().Be(first);
    }

    [Fact]
    public void CreateTag_ForAnExistingTag_MovesIt()
    {
        this._client.CreateTag("v1.0.0", "first");
        var head = this._git.Commit("a.txt", "second");

        this._client.CreateTag("v1.0.0", "moved");

        this._git.Git("rev-parse v1.0.0^{commit}").Should().Be(head);
        this._client.GetTagMessage("v1.0.0").Should().Be("moved");
    }


    [Fact]
    public void GetRemoteTagTarget_OfAnAnnotatedTagOnOrigin_IsTheCommitItPointsAt_AndNullWhenOriginHasNoSuchTag()
    {
        this._client.CreateTag("v1.0.0", "release");
        this._client.Push("v1.0.0");

        this._client.GetRemoteTagTarget("v1.0.0").Should().Be(this._git.Git("rev-parse HEAD"));
        this._client.GetRemoteTagTarget("v2.0.0").Should().BeNull();
    }

    [Fact]
    public void DeleteRemoteRef_OfATagThatIsGone_DoesNothing_SoAStepThatDeletesCanBeRepeated()
    {
        this._client.CreateTag("v1.0.0", "release");
        this._client.Push("v1.0.0");

        this._client.DeleteRemoteRef("v1.0.0");
        this._client.RemoteRefExists("v1.0.0").Should().BeFalse();

        var again = () => this._client.DeleteRemoteRef("v1.0.0");
        again.Should().NotThrow();
    }
    [Fact]
    public void GetTagMessage_ForATagThatDoesNotExist_IsNull()
    {
        this._client.GetTagMessage("nope").Should().BeNull();
    }

    [Fact]
    public void GetTagRefs_ReturnsTheFullRefsMatchingThePattern()
    {
        this._client.CreateTag("vnext-1.0.0", "a");
        this._client.CreateTag("vnext-1.1.0", "b");
        this._client.CreateTag("other-1.0.0", "c");

        this._client.GetTagRefs("vnext-*").Should().BeEquivalentTo("refs/tags/vnext-1.0.0", "refs/tags/vnext-1.1.0");
    }

    [Fact]
    public void Push_OfATag_PublishesItToTheRemote()
    {
        this._client.CreateTag("v1.0.0", "release");

        this._client.Push("v1.0.0");

        this._git.RemoteGit("tag --list").Should().Be("v1.0.0");
    }

    [Fact]
    public void Push_OfABranchRefspec_CreatesTheRemoteBranch()
    {
        this._client.Push("HEAD:refs/heads/release-1.2.0");

        this._git.RemoteGit("branch --list release-1.2.0").Should().Contain("release-1.2.0");
    }

    [Fact]
    public void Push_ThatIsNotAFastForward_IsRejectedUnlessForced()
    {
        this._git.Git("checkout -b topic");
        this._git.Commit("a.txt", "one");
        this._client.Push("topic");
        this._git.Git("reset --hard main");
        var rewritten = this._git.Commit("b.txt", "different");

        var rejected = () => this._client.Push("topic");
        rejected.Should().Throw<Exception>();

        this._client.Push("topic", force: true);
        this._git.RemoteGit("rev-parse topic").Should().Be(rewritten);
    }

    [Fact]
    public void DeleteRemoteRef_RemovesARemoteTag()
    {
        this._client.CreateTag("v1.0.0", "release");
        this._client.Push("v1.0.0");

        this._client.DeleteRemoteRef("v1.0.0");

        this._git.RemoteGit("tag --list").Should().BeEmpty();
    }

    [Fact]
    public void DeleteRemoteRef_RemovesARemoteBranch()
    {
        this._client.Push("HEAD:refs/heads/release-1.2.0");

        this._client.DeleteRemoteRef("release-1.2.0");

        this._git.RemoteGit("branch --list release-1.2.0").Should().BeEmpty();
    }

    [Fact]
    public void GetRemoteBranches_ReturnsTheBranchNamesMatchingThePattern()
    {
        this._client.Push("HEAD:refs/heads/release-1.2.0");
        this._client.Push("HEAD:refs/heads/release-1.3.0");
        this._client.Push("HEAD:refs/heads/hotfix-1.2.1");

        this._client.GetRemoteBranches("release-*").Should().BeEquivalentTo("release-1.2.0", "release-1.3.0");
    }

    [Fact]
    public void RemoteBranchExists_IsTrueOnlyForABranchOnTheRemote()
    {
        this._client.RemoteBranchExists(this._git.WorkPath, "main").Should().BeTrue();
        this._client.RemoteBranchExists(this._git.WorkPath, "master").Should().BeFalse();
    }

    [Fact]
    public void Fetch_BringsInWhatOthersPushed()
    {
        this._git.PushFromAnotherClone("remote-change.txt", "from someone else");

        this._client.Fetch("main");

        this._git.Git("log origin/main --format=%s").Should().Contain("from someone else");
    }

    [Fact]
    public void GetTagsMergedInto_ReturnsTheTagsReachableFromTheRemoteBranch()
    {
        this._client.CreateTag("v1.0.0", "on main");
        this._client.Push("v1.0.0");
        this._git.Git("checkout -b topic");
        this._git.Commit("a.txt", "topic work");
        this._client.CreateTag("v2.0.0", "only on topic");

        this._client.GetTagsMergedInto("main").Should().Equal("v1.0.0");
    }

    [Fact]
    public void GetChangedFiles_ListsTheFilesChangedWithinTheRangeAsRelativePaths()
    {
        var before = this._git.Git("rev-parse HEAD");
        this._git.Commit("src/Lib/a.cs", "add");
        this._git.Commit("README.md", "edit");

        this._client.GetChangedFiles(this._git.WorkPath, $"{before}..HEAD").Should().BeEquivalentTo("src/Lib/a.cs", "README.md");
    }

    [Fact]
    public void GetChangedFiles_IncludesDeletedFiles()
    {
        this._git.Commit("gone.txt", "add");
        var before = this._git.Git("rev-parse HEAD");
        this._git.Git("rm gone.txt");
        this._git.Git("commit -m remove");

        this._client.GetChangedFiles(this._git.WorkPath, $"{before}..HEAD").Should().Equal("gone.txt");
    }

    [Fact]
    public void GetChangedFiles_ForARangeGitCannotResolve_Throws()
    {
        var act = () => this._client.GetChangedFiles(this._git.WorkPath, "nope..alsonope");

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void GetCommitMessages_ReturnsOneMessagePerCommitWithinTheRange()
    {
        var before = this._git.Git("rev-parse HEAD");
        this._git.Commit("a.txt", "fix #12");
        this._git.Commit("b.txt", "feature #13");

        this._client.GetCommitMessages(this._git.WorkPath, $"{before}..HEAD").Should().BeEquivalentTo("fix #12", "feature #13");
    }

    [Fact]
    public void GetCommits_ReturnsTheHashAndSubjectNewestFirst()
    {
        var before = this._git.Git("rev-parse HEAD");
        var one = this._git.Commit("a.txt", "one");
        var two = this._git.Commit("b.txt", "two");

        var commits = this._client.GetCommits($"{before}..HEAD");

        commits.Select(c => (c.Id, c.Subject)).Should().Equal((two, "two"), (one, "one"));
    }

    [Fact]
    public void GetRepository_ReadsTheBranchRemoteAndCommitOfTheWorkingClone()
    {
        // Nuke only parses URL remotes (https/ssh), not the local path the sandbox pushes to
        this._git.Git("config remote.origin.url https://example.com/test/repo.git");

        var repository = this._client.GetRepository(this._git.WorkPath);

        repository.Branch.Should().Be("main");
        repository.Identifier.Should().Be("test/repo");
        repository.Commit.Should().Be(this._git.Git("rev-parse HEAD"));
    }

    [Fact]
    public void IsAncestor_WhenTheOtherBranchWasCutFromIt_IsTrue()
    {
        var main = this._git.Git("rev-parse --abbrev-ref HEAD");
        this._git.Git("checkout -b release");
        this._git.Commit("a.txt", "work on the release");

        this._client.IsAncestor(main, "release").Should().BeTrue();
    }

    [Fact]
    public void IsAncestor_WhenTheBaseHasCommitsTheOtherBranchDoesNot_IsFalse()
    {
        var main = this._git.Git("rev-parse --abbrev-ref HEAD");
        this._git.Git("checkout -b release");
        this._git.Commit("a.txt", "work on the release");
        this._git.Git($"checkout {main}");
        this._git.Commit("b.txt", "a hotfix released after the release was cut");

        this._client.IsAncestor(main, "release").Should().BeFalse();
    }

    [Fact]
    public void IsAncestor_WhenTheBaseWasMergedIn_IsTrue()
    {
        var main = this._git.Git("rev-parse --abbrev-ref HEAD");
        this._git.Git("checkout -b release");
        this._git.Commit("a.txt", "work on the release");
        this._git.Git($"checkout {main}");
        this._git.Commit("b.txt", "a hotfix");
        this._git.Git("checkout release");
        this._git.Git($"merge --no-ff -m sync {main}");

        this._client.IsAncestor(main, "release").Should().BeTrue();
    }

    [Fact]
    public void IsAncestor_WhenARefDoesNotExist_CannotSay()
    {
        this._client.IsAncestor("origin/nowhere", "HEAD").Should().BeNull();
    }
}
