using System.IO.Abstractions;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Tests.Internal;

public class PluginContextTests
{
    private static readonly AbsolutePath _root = (AbsolutePath)Path.GetTempPath();

    [Theory]
    [InlineData(Tone.Regular)]
    [InlineData(Tone.NineteenTwenties)]
    [InlineData(Tone.Pirate)]
    public void Tone_WhenPinned_IsTheOnePinned(Tone tone)
    {
        var context = new PluginContext(_root, "test", staticVersioning: false, sbomPackageId: null, new FileSystem(), tone);

        context.Tone.Should().Be(tone);
    }

    [Fact]
    public void Tone_WhenNotPinned_IsPickedFromTheKnownTones()
    {
        var context = new PluginContext(_root, "test", staticVersioning: false, sbomPackageId: null, new FileSystem());

        Enum.IsDefined(context.Tone).Should().BeTrue();
    }

    [Fact]
    public void SbomPackageId_IsTheNameTheBuildDefinitionGave_AndTheSbomsAreOnWhenThereIsOne()
    {
        var context = new PluginContext(_root, "test", staticVersioning: false, sbomPackageId: "Demo.sbom", new FileSystem());

        context.SbomPackageId.Should().Be("Demo.sbom");
        context.IncludeSbom.Should().BeTrue();
    }

    [Fact]
    public void SbomPackageId_WhenTheBuildDefinitionDidNotAsk_IsNull_AndTheSbomsAreOff()
    {
        var context = new PluginContext(_root, "test", staticVersioning: false, sbomPackageId: null, new FileSystem());

        context.SbomPackageId.Should().BeNull();
        context.IncludeSbom.Should().BeFalse();
    }
}
