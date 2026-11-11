using System;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Internal;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

// What an image is called, with and without the docker settings.
public class DockerArtifactNamerTests
{
    private static DockerSettings Settings() =>
        new()
        {
            PushRegistry = "ghcr.io/org",
            RegistryName = "ghcr.io",
            RepositoryName = "org",
            Org = "acme",
            BuildTimeTags = [],
        };

    [Fact]
    public void NameFor_QualifiesTheNameWithTheRepositoryAndRegistry()
    {
        var name = new DockerArtifactNamer(new DockerSettingsProvider(Settings())).NameFor("My.App");

        name.NativeName.Should().Be("my-app");
        name.NativeFullName.Should().Be("org/my-app");
        name.FullyQualifiedName.Should().Be("ghcr.io/org/my-app");
        name.Org.Should().Be("acme");
    }

    [Fact]
    public void NameFor_WhenDockerWasNeverSetUp_NamesTheImageByItsOwnNameInsteadOfFailing()
    {
        var name = new DockerArtifactNamer(new DockerSettingsProvider(null)).NameFor("My.App");

        name.NativeName.Should().Be("my-app");
        name.NativeFullName.Should().Be("my-app");
        name.FullyQualifiedName.Should().Be("my-app", "a build with no docker settings plans the image and lists it, but builds and pushes nothing");
        name.Org.Should().BeEmpty();
    }

    [Fact]
    public void TheSettings_StillRefuseToBeReadWhenDockerWasNeverSetUp()
    {
        var read = () => new DockerSettingsProvider(null).Settings;

        read.Should().Throw<InvalidOperationException>().WithMessage("*Docker Setup has not been performed*");
    }
}
