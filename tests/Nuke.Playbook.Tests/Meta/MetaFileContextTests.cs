using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Meta;
using Tommy;

namespace Nuke.Playbook.Tests.Meta;

public class MetaFileContextTests
{
    private static MetaFileContext Context() =>
        new() { File = new ParsedMetaFile { Data = new TomlTable(), Name = "x", Path = AbsolutePath.Create("/repo/x/build.toml") } };

    [Fact]
    public void Require_OfAConditionThatHolds_AddsNoErrorAndReturnsTrue()
    {
        var context = Context();

        context.Require(true, "nope").Should().BeTrue();

        context.HasErrors.Should().BeFalse();
    }

    [Fact]
    public void Require_OfAConditionThatFails_AddsTheErrorAndReturnsFalse_SoSeveralCanBeCheckedTogether()
    {
        var context = Context();

        var results = new[] { context.Require(false, "first"), context.Require(true, "skipped"), context.Require(false, "second") };

        results.Should().Equal(false, true, false);
        context.Errors.Should().Equal("first", "second");
    }
}
