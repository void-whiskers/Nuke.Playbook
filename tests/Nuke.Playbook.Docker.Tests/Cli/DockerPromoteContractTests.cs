using System;
using System.IO;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli.Internal;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Docker.Tests.Cli;

// The promote step against a real registry: the candidate image is built and pushed at its release candidate tag, and promoting it puts the same
// image in the registry at the release version, the tags its meta file lists and latest - with docker, the registry and the service all real.
[Collection(DockerCollection.Name)]
public sealed class DockerPromoteContractTests
{
    private const string Dockerfile = "FROM scratch\nCOPY hello.txt /hello.txt\n";
    private readonly string _name = $"app{Guid.NewGuid():N}"[..16];

    private readonly DockerSandbox _sandbox;

    public DockerPromoteContractTests(DockerSandbox sandbox)
    {
        this._sandbox = sandbox;
    }

    private string Repository => $"org/{this._name}";

    private ApplicationImage Image()
    {
        var folder = this._sandbox.BuildContext(this._name, Dockerfile);
        return new ApplicationImage
        {
            Name = this._name,
            DockerFile = (AbsolutePath)Path.Combine(folder, "Dockerfile"),
            Tags = ["stable"],
            Labels = [],
            BuildArgs = [],
            RepositoryUrl = "https://example.com/org/repo",
            ArtifactName = new DockerArtifactName(this._name, this.Repository, $"{this._sandbox.Host}/{this.Repository}", "org"),
        };
    }

    [Fact]
    public void Promote_PutsTheCandidateInTheRegistryAtTheReleaseVersion()
    {
        var image = this.Image();
        var version = new VersionSet { Original = Version.Parse("1.0.0"), Updated = Version.Parse("1.1.0-rc.1") };
        var cli = new DockerCli(new SettingsProvider());
        var candidate = new VersionedBuildItem<ApplicationImage> { Name = this._name, ItemFolder = (AbsolutePath)Path.GetDirectoryName(image.DockerFile)!, Version = version, Actions = [image] };
        cli.BuildAndLoadForPush([candidate], null, provenance: true);
        cli.PushLoaded([candidate]);
        this._sandbox.Tags(this.Repository).Should().NotContain(["1.1.0", "stable", "latest"], "only the candidate has been published, with the meta file's tags held back");

        var context = new FakeBuildContext
        {
            BuildItems = TestCore.Items(new VersionedBuildItem([image]) { Name = this._name, ItemFolder = (AbsolutePath)Path.GetDirectoryName(image.DockerFile)!, Version = version }),
        };
        var fileSystem = new System.IO.Abstractions.FileSystem();
        using var archives = new ImageArchives(context, cli, fileSystem);
        new DockerService(context, cli, new SettingsProvider(), new LocalBaseImageResolver(context), fileSystem, archives, new StaticScanners(), new DockerScanSettings((Nuke.Playbook.Docker.Scanning.Severity?)null)).Promote();

        this._sandbox.Tags(this.Repository).Should().Contain(["1.1.0-rc.1", "1.1.0", "stable", "latest"]);
        this.Digest("1.1.0").Should().Be(this.Digest("1.1.0-rc.1"), "promoting does not build anything new");
        this.Provenance("1.1.0").Should().Contain("\"SLSA\"");
    }

    private string Digest(string tag) => DockerSandbox.Docker($"buildx imagetools inspect {this._sandbox.Host}/{this.Repository}:{tag} --format \"{{{{.Manifest.Digest}}}}\"", stdoutOnly: true).Trim();

    private string Provenance(string tag) => DockerSandbox.Docker($"buildx imagetools inspect {this._sandbox.Host}/{this.Repository}:{tag} --format \"{{{{json .Provenance}}}}\"", stdoutOnly: true);

    private sealed class SettingsProvider : IDockerSettingsProvider
    {
        public DockerSettings Settings { get; } = new()
        {
            PushRegistry = "unused",
            RegistryName = "unused",
            RepositoryName = "org",
            Org = "org",
            BuildTimeTags = [],
        };
    }
}
