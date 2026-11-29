using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

public class DockerImageResolverTests
{
    [Fact]
    public void AMetaFileWithoutADockerTable_HasNoDockerMeta()
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/Library");

        h.ImageResolver.Read(h.ContextOf("src/Lib")).Should().BeNull();
    }

    [Fact]
    public void TheDockerTableAndTheDockerfilesBesideIt_AreRead()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage");

        var docker = h.ImageResolver.Read(h.ContextOf("src/Base"))!;

        docker.Info.Tags.Should().Equal("stable");
        docker.Files.Select(f => f.ImageName).Should().Equal("dotnet");
    }

    [Theory]
    [InlineData(0, "Unable to locate a docker image for this widget")]
    [InlineData(2, "Multiple docker images found for this widget")]
    public void ADockerPackageThatNeedsOneImage_ReportsNoneOrSeveralByName(int extraFiles, string error)
    {
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage");
        h.Without("src/Base/dotnet.dockerfile");
        for (var i = 0; i < extraFiles; i++)
        {
            h.With($"src/Base/image{i}.dockerfile", "FROM scratch");
        }

        var context = h.ContextOf("src/Base");
        var file = h.ImageResolver.SingleDockerFile(context, h.ImageResolver.Read(context)!, "widget");

        file.Should().BeNull();
        context.Errors.Should().Equal(error);
    }

    [Fact]
    public void ApplicationImages_CarryTheDockerTableTheRootDirAndTheConfigurationTheyWereGiven()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/Application");
        var context = h.ContextOf("src/App");
        var docker = h.ImageResolver.Read(context)!;
        DockerImageConfiguration configuring = (_, builder, _) => builder;

        var image = h.ImageResolver.CreateApplicationImage(docker, docker.Files.Single(), MetaHarness.Root / "out", configuring);

        image.Name.Should().Be(docker.Files.Single().ImageName);
        image.Tags.Should().BeEquivalentTo(docker.Info.Tags);
        image.LocalBase.Should().Be(docker.Info.LocalBase);
        image.RootDir.Should().Be(MetaHarness.Root / "out");
        image.Configuring.Should().BeSameAs(configuring);
    }
}
