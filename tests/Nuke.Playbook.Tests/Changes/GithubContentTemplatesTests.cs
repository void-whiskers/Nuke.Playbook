using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Internal.Github.Content;

namespace Nuke.Playbook.Tests.Changes;

// snapshots every file embedded next to GithubContent as-is (only {{BuildNumber}} substituted - the one
// placeholder simple enough to fill generically; completed_build.md/failed_build.md's other placeholders
// are covered with real data by GithubPrCommentExtensionsTests instead) - catches accidental wording/
// formatting changes to any of them, including ones with no dedicated rendering test of their own.
public class GithubContentTemplatesTests
{
    public static IEnumerable<object[]> TemplateFiles =>
        EmbeddedResources.AllFiles<GithubContent>().Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(TemplateFiles))]
    public Task Template_MatchesApprovedContent(string fileName)
    {
        var content = EmbeddedResources.GetResource<GithubContent>(fileName)
            .Replace("{{BuildNumber}}", "[1.1.1-boop.42](https://example.com)", StringComparison.Ordinal);

        return Verify(content, "md").UseParameters(fileName);
    }
}
