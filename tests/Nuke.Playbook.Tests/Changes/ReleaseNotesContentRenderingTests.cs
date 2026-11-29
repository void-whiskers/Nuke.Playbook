using Nuke.Playbook.Changes;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Tests.Changes.ContentRendering;

namespace Nuke.Playbook.Tests.Changes;

public class ReleaseNotesContentRenderingTests
{
    public static IEnumerable<object[]> ContentFixtures =>
        EmbeddedResources.AllFiles<ContentRenderingFiles>().Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(ContentFixtures))]
    public Task ToMarkdown_RendersNoteContent(string fixtureFileName)
    {
        var summary = new ReleaseNotesSummary
        {
            Notes =
            [
                new ReleaseNote
                {
                    IssueId = "789",
                    IssueTitle = "Sample issue",
                    IssueUrl = "https://github.com/example/repo/issues/789",
                    Notes = EmbeddedResources.GetResource<ContentRenderingFiles>(fixtureFileName)
                }
            ],
            Components = []
        };

        return Verify(summary.ToMarkdown(), "md")
            .UseParameters(fixtureFileName);
    }
}
