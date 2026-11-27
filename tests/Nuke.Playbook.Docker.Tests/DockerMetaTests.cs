using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

public class DockerMetaTests
{
    private static DockerComponent Component(MetaHarness h) => new(h.ImageResolver);

    [Fact]
    public void BaseImage_BecomesABaseImageNamedAfterItsDockerfile()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage");

        var outcome = h.ParseOne("src/Base", Component(h));

        outcome.HasErrors.Should().BeFalse();
        var image = outcome.Only<BaseImage>();
        image.Name.Should().Be("dotnet");
        image.Tags.Should().Equal("stable");
        image.Labels.Should().Equal("team=core");
        image.BuildArgs.Should().Equal("VERSION=1");
        image.ArtifactName.FullyQualifiedName.Should().Be("registry/org/dotnet");
        image.RepositoryUrl.Should().StartWith("https://");
    }

    [Fact]
    public void BaseImage_WithOneDockerfilePerImage_MakesAnImageForEach()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage").With("src/Base/sdk.dockerfile", "FROM scratch");

        var outcome = h.ParseOne("src/Base", Component(h));

        outcome.Of<BaseImage>().Select(i => i.Name).Should().BeEquivalentTo("dotnet", "sdk");
    }

    [Fact]
    public void ADockerfileWithNoName_IsNamedAfterTheFolder()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage")
            .Without("src/Base/dotnet.dockerfile")
            .With("src/Base/.dockerfile", "FROM scratch");

        h.ParseOne("src/Base", Component(h)).Only<BaseImage>().Name.Should().Be("Base");
    }

    [Fact]
    public void Application_BecomesAnApplicationImageWithItsLocalBase()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/Application");

        var image = h.ParseOne("src/App", Component(h)).Only<ApplicationImage>();

        image.Name.Should().Be("app");
        image.LocalBase.Should().Be("dotnet");
    }

    [Theory]
    [InlineData("Meta/Docker/BaseImage", "src/Base", "src/Base/dotnet.dockerfile")]
    [InlineData("Meta/Docker/Application", "src/App", "src/App/app.dockerfile")]
    public void AnImageWithNoDockerfile_IsAnError(string fixture, string folder, string dockerfile)
    {
        var h = new MetaHarness().Fixture(fixture).Without(dockerfile);

        var outcome = h.ParseOne(folder, Component(h));

        outcome.Errors.Should().Equal("Unable to locate suitable docker image");
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void ADockerTableOnAPackageOfAnotherKind_IsLeftToThatKind()
    {
        // a dotnet executable carries a [docker] table too - the docker component must not claim it
        var h = new MetaHarness().Fixture("Meta/Dotnet/Executable");

        h.ParseOne("src/App", Component(h)).Actions.Should().BeEmpty();
    }

    [Fact]
    public void ContentsThatAreNotARecognisedKind_AreIgnoredNotReported()
    {
        // 'Weird' is not a DockerPackageType, so it is treated as another plugin's kind rather than a mistake - a typo
        // in contents next to a [docker] table is therefore only noticed if nothing else produces an action
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage").Edit("src/Base/build.toml", t => t.Replace("BaseImage", "Weird", StringComparison.Ordinal));

        var outcome = h.ParseOne("src/Base", Component(h));

        outcome.Actions.Should().BeEmpty();
        outcome.HasErrors.Should().BeFalse();
    }

    [Fact]
    public void AMetaFileWithoutADockerTable_IsNotAnImage()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/BaseImage").Edit("src/Base/build.toml", t => t[..t.IndexOf("[docker]", StringComparison.Ordinal)]);

        h.ParseOne("src/Base", Component(h)).Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task AnApplicationWhoseLocalBaseIsInTheRepository_Validates()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/ApplicationOnBase");

        (await h.ParseAsync(Component(h))).Should().AllSatisfy(o => o.HasErrors.Should().BeFalse());
    }

    [Fact]
    public async Task AnApplicationWhoseLocalBaseIsNotInTheRepository_IsAnError()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/Application");

        (await h.ParseOneAsync("src/App", Component(h))).Errors.Should().ContainSingle()
            .Which.Should().Be("App Image 'app' has a local base image 'dotnet', but base image is not found in this repository.");
    }

    [Fact]
    public void AnApplicationWithoutALocalBase_NeedsNoBaseImageInTheRepository()
    {
        var h = new MetaHarness().Fixture("Meta/Docker/Application").Edit("src/App/build.toml", t => t.Replace("localBaseImage = 'dotnet'\n", string.Empty, StringComparison.Ordinal));

        h.ParseOne("src/App", Component(h)).HasErrors.Should().BeFalse();
    }
}
