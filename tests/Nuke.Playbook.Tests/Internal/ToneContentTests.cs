using AwesomeAssertions;
using Nuke.Playbook.Context;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Internal.Github;
using Nuke.Playbook.Internal.Github.Content;

namespace Nuke.Playbook.Tests.Internal;

// Every PR comment is rendered from a template for the build's tone, picked at random per build - a tone with a
// missing template fails any pull request build that draws it.
public class ToneContentTests
{
    private static readonly string[] _templates = ["build_started.md", "completed_build.md", "completed_versioning_pr.md", "failed_build.md", "retargeted_pr.md", "hotfix_merge_pr.md"];

    public static TheoryData<Tone> AllTones() => new(Enum.GetValues<Tone>());

    [Theory]
    [MemberData(nameof(AllTones))]
    public void EveryTone_HasAllTheCommentTemplates(Tone tone)
    {
        foreach (var template in _templates)
        {
            var act = () => EmbeddedResources.GetResource<GithubContent>($"{tone}.{template}");

            act.Should().NotThrow($"{tone} needs a {template}");
        }
    }

    [Theory]
    [MemberData(nameof(AllTones))]
    public void EveryTonesRetargetedComment_NamesBothBranchesAndHowToMergeTheNewOne_WithNothingLeftToFillIn(Tone tone)
    {
        var comment = PrCommentExtensions.ToRetargetedComment<GithubContent>("release-1.0.0", "release-1.1.0", tone);

        comment.Should().Contain("release-1.0.0").And.Contain("release-1.1.0");
        comment.Should().Contain("git merge origin/release-1.1.0", "every tone says how to bring the new branch in");
        comment.Should().NotContain("{{", $"{tone}'s comment has a placeholder that was not filled in");
    }

    [Theory]
    [MemberData(nameof(AllTones))]
    public void EveryTonesHotfixMergeBody_NamesTheBranchesGivesTheCommandsToResolveItAndSaysAMaintainerPushesAMergeCommit(Tone tone)
    {
        var body = PrCommentExtensions.ToHotfixMergeComment<GithubContent>("1.1.1", "release-1.2.0", "main", "hotfix-merge/1.1.1-into-release-1.2.0", tone);

        body.Should().Contain("1.1.1").And.Contain("release-1.2.0").And.Contain("main");
        body.Should().Contain("merge commit", "the point is to say how to merge it").And.Contain("conflict");
        body.Should().Contain("bypass", "only someone who can push to the protected release branch can do it").And.Contain("maintainer");
        body.Should().Contain("git checkout release-1.2.0").And.Contain("git merge --no-ff origin/hotfix-merge/1.1.1-into-release-1.2.0", "the reader has to resolve the conflicts, and is told how")
            .And.Contain("git push origin release-1.2.0");
        body.Should().NotContain("{{", $"{tone}'s body has a placeholder that was not filled in");
    }
}
