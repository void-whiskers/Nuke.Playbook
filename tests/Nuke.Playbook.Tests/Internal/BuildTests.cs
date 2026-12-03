using System.IO.Abstractions.TestingHelpers;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using PlaybookBuild = Nuke.Playbook.Internal.Build;

namespace Nuke.Playbook.Tests.Internal;

public class BuildTests
{
    [Fact]
    public void EveryOption_ReturnsTheSameBuilderSoTheyChain()
    {
        var build = (PlaybookBuild)PlaybookBuild.For("test");

        build.WithArt<TestGallery>().Should().BeSameAs(build);
        build.WithStaticVersioning().Should().BeSameAs(build);
        build.WithSbom("Demo.sbom").Should().BeSameAs(build);
        build.WithRootDirectory((AbsolutePath)"/repo").Should().BeSameAs(build);
        build.WithFileSystem(new MockFileSystem()).Should().BeSameAs(build);
        build.WithTone(Tone.Regular).Should().BeSameAs(build);
        build.WithAdditionalPlugin(typeof(BuildTests), (_, _) => { }).Should().BeSameAs(build);
    }

    [Fact]
    public void For_StartsANewBuilderEachTime()
    {
        PlaybookBuild.For("a").Should().NotBeSameAs(PlaybookBuild.For("a"));
    }

    private sealed class TestGallery : ArtGallery
    { }
}
