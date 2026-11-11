using AwesomeAssertions;
using Nuke.Playbook.Context;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Internal.Github.Content;

namespace Nuke.Playbook.Tests.Internal;

// Every PR comment is rendered from a template for the build's tone, picked at random per build - a tone with a
// missing template fails any pull request build that draws it.
public class ToneContentTests
{
    private static readonly string[] _templates = ["build_started.md", "completed_build.md", "completed_versioning_pr.md", "failed_build.md"];

    public static TheoryData<Tone> AllTones() => new(Enum.GetValues<Tone>());

    [Theory]
    [MemberData(nameof(AllTones))]
    public void EveryTone_HasAllFourCommentTemplates(Tone tone)
    {
        foreach (var template in _templates)
        {
            var act = () => EmbeddedResources.GetResource<GithubContent>($"{tone}.{template}");

            act.Should().NotThrow($"{tone} needs a {template}");
        }
    }
}
