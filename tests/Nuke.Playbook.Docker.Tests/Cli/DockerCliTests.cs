using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli.Internal;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Docker.Tests.Cli;

// Contract tests: DockerCli runs the real docker and buildx against a throwaway registry on a loopback port, with images built from a
// real (tiny, `FROM scratch`) Dockerfile. What it did is read back from the daemon and from the registry.
[Collection(DockerCollection.Name)]
public sealed class DockerCliTests : IDisposable
{
    private const string Dockerfile = """
                                      ARG base_image=does-not-exist.invalid/none:1
                                      FROM ${base_image}
                                      ARG base_image
                                      ARG greeting=hello
                                      LABEL greeting=${greeting} base=${base_image}
                                      COPY hello.txt /hello.txt
                                      """;

    private readonly DockerCli _cli;
    private readonly string _name = $"app{Guid.NewGuid():N}"[..16];

    private readonly DockerSandbox _sandbox;

    public DockerCliTests(DockerSandbox sandbox)
    {
        this._sandbox = sandbox;
        this._cli = new DockerCli(new SettingsProvider());
    }

    private string Repository => $"org/{this._name}";

    public void Dispose()
    {
        // the images this test loaded (best effort: tests that load nothing have nothing to remove)
        DockerSandbox.Docker($"images --filter reference={this._sandbox.Host}/{this.Repository} --format {{{{.Repository}}}}:{{{{.Tag}}}}", ignoreFailure: true)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .ToList()
            .ForEach(image => DockerSandbox.Docker($"rmi --force {image.Trim()}", ignoreFailure: true));
    }

    private string Reference(string tag) => $"{this._sandbox.Host}/{this.Repository}:{tag}";

    private VersionedBuildItem<ApplicationImage> Image(string dockerfile = Dockerfile, string[]? buildArgs = null, string[]? labels = null, string version = "1.2.3")
    {
        var folder = this._sandbox.BuildContext(this._name, dockerfile);
        return new VersionedBuildItem<ApplicationImage>
        {
            Name = this._name,
            ItemFolder = (AbsolutePath)folder,
            Version = new VersionSet { Original = Version.Parse(version), Updated = null },
            Actions =
            [
                new ApplicationImage
                {
                    Name = this._name,
                    DockerFile = (AbsolutePath)Path.Combine(folder, "Dockerfile"),
                    Tags = ["extra"],
                    Labels = labels ?? [],
                    BuildArgs = buildArgs ?? [],
                    RepositoryUrl = "https://example.com/org/repo",
                    ArtifactName = new DockerArtifactName(this._name, this.Repository, $"{this._sandbox.Host}/{this.Repository}", "org"),
                },
            ],
        };
    }

    private static string Digest(string reference) => DockerSandbox.Docker($"buildx imagetools inspect {reference} --format \"{{{{.Manifest.Digest}}}}\"").Trim();

    private static string Provenance(string reference) => DockerSandbox.Docker($"buildx imagetools inspect {reference} --format \"{{{{json .Provenance}}}}\"");

    private static string Inspect(string reference, string format) => DockerSandbox.Docker($"image inspect --format \"{format}\" {reference}").Trim();

    [Fact]
    public void BuildAndLoad_LoadsTheImageIntoTheDaemonUnderItsVersionAndTheBuildTimeTags_ButNotTheMetaFilesTags()
    {
        this._cli.BuildAndLoad([this.Image()], image => "scratch");

        foreach (var tag in new[] { "1.2.3", "sha-abc" })
        {
            Inspect(this.Reference(tag), "{{.Id}}").Should().StartWith("sha256:", $"tag {tag} should be loaded");
        }

        DockerSandbox.Docker($"image inspect {this.Reference("extra")}", ignoreFailure: true).Should().Contain("No such image", "the meta file's tags are for a release");
    }


    // the image is saved to a file and the pinned Syft image is run over the folder holding it: no daemon is given to the scanner
    [Fact]
    public void GenerateSbom_OfASavedImage_WritesACycloneDxDocumentNamedAndVersionedAsAsked()
    {
        var item = this.Image();
        this._cli.BuildAndLoad([item], image => "scratch");
        var folder = Directory.CreateTempSubdirectory("sbom-test-").FullName;
        try
        {
            // the archive and the file made from it are in different folders: the scanner is given the first read only, and writes to the second
            var archive = (AbsolutePath)Path.Combine(folder, "images", "image.tar");
            var output = (AbsolutePath)Path.Combine(folder, "sbom", "image.cdx.json");
            Directory.CreateDirectory(archive.Parent);
            Directory.CreateDirectory(output.Parent);

            this._cli.Save(this.Reference("1.2.3"), archive);
            this._cli.GenerateSbom(archive, output, this.Repository, "1.2.3");

            var text = System.IO.File.ReadAllText(output);
            using var document = System.Text.Json.JsonDocument.Parse(text);
            var root = document.RootElement;
            root.GetProperty("bomFormat").GetString().Should().Be("CycloneDX");
            root.GetProperty("specVersion").GetString().Should().Be("1.6");
            var component = root.GetProperty("metadata").GetProperty("component");
            component.GetProperty("name").GetString().Should().Be(this.Repository);
            component.GetProperty("version").GetString().Should().Be("1.2.3");
            component.GetProperty("type").GetString().Should().Be("container");

            // the tools are the list every version of the format has, and the document is not on one line: the viewers in common use read nothing else
            var tools = root.GetProperty("metadata").GetProperty("tools");
            tools.ValueKind.Should().Be(System.Text.Json.JsonValueKind.Array);
            tools[0].GetProperty("name").GetString().Should().Be("syft");
            text.Split('\n').Length.Should().BeGreaterThan(10);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
    [Fact]
    public void BuildAndLoad_PutsTheLabelsAndBuildArgsOnTheImage()
    {
        this._cli.BuildAndLoad([this.Image(buildArgs: ["greeting=hi"], labels: ["extra.label=yes"])], image => "scratch");

        Inspect(this.Reference("1.2.3"), "{{index .Config.Labels \\\"greeting\\\"}}").Should().Be("hi");
        Inspect(this.Reference("1.2.3"), "{{index .Config.Labels \\\"extra.label\\\"}}").Should().Be("yes");
        Inspect(this.Reference("1.2.3"), "{{index .Config.Labels \\\"org.opencontainers.image.source\\\"}}").Should().Be("https://example.com/org/repo");
    }

    [Fact]
    public void BuildAndLoad_PassesTheLocalBaseImageAsTheBaseImageBuildArg()
    {
        this._cli.BuildAndLoad([this.Image()], image => "scratch");

        Inspect(this.Reference("1.2.3"), "{{index .Config.Labels \\\"base\\\"}}").Should().Be("scratch");
    }

    [Fact]
    public void BuildAndLoad_WithoutALocalBase_BuildsFromTheDockerfilesOwnBase()
    {
        // the Dockerfile's default base does not exist, so this only builds when no base_image is passed over it
        var build = () => this._cli.BuildAndLoad([this.Image()]);

        build.Should().Throw<ProcessException>();
    }

    private static readonly string _scratchDockerfile = Dockerfile.Replace("does-not-exist.invalid/none:1", "scratch", StringComparison.Ordinal);

    // an image is built once, loaded, and then pushed: the way a build that checks the image before it pushes it does it
    private void BuildLoadAndPush(VersionedBuildItem<ApplicationImage> image, bool provenance = true) =>
        this.BuildLoadAndPush(image, null, provenance);

    private void BuildLoadAndPush(VersionedBuildItem<ApplicationImage> image, Func<ApplicationImage, string?>? resolveLocalBase, bool provenance = true)
    {
        this._cli.BuildAndLoadForPush([image], resolveLocalBase, provenance);
        this._cli.PushLoaded([image]);
    }

    [Fact]
    public void BuildAndLoadForPush_WritesTheBuildCacheToTheRegistry_AndPushesNothingElse()
    {
        this._cli.BuildAndLoadForPush([this.Image(_scratchDockerfile)], null, provenance: true);

        this._sandbox.Tags(this.Repository).Should().Equal("cache");
        Inspect(this.Reference("1.2.3"), "{{.Id}}").Should().StartWith("sha256:", "it is loaded, to be checked");
    }

    [Fact]
    public void PushLoaded_PutsTheVersionAndTheBuildTimeTagsInTheRegistry_AndTheBuildCacheIsThere()
    {
        this.BuildLoadAndPush(this.Image(_scratchDockerfile));

        // not "extra", which the meta file lists: that is added when the candidate is promoted
        this._sandbox.Tags(this.Repository).Should().Equal("1.2.3", "cache", "sha-abc");
    }

    [Fact]
    public void PushLoaded_PushesTheImageThatWasLoaded_NotAnotherBuildOfIt()
    {
        var image = this.Image(_scratchDockerfile);
        this._cli.BuildAndLoadForPush([image], null, provenance: true);
        var loaded = Inspect(this.Reference("1.2.3"), "{{.Id}}");

        this._cli.PushLoaded([image]);

        Digest(this.Reference("1.2.3")).Should().Be(loaded, "the registry has the image that was scanned: the same index, with its attestation");
        Digest(this.Reference("sha-abc")).Should().Be(loaded);
    }

    [Fact]
    public void PushLoaded_AttachesTheProvenanceTheImageWasBuiltWith()
    {
        this.BuildLoadAndPush(this.Image(_scratchDockerfile));

        Provenance(this.Reference("1.2.3")).Should().Contain("\"SLSA\"");
    }

    [Fact]
    public void PushLoaded_OfAnImageBuiltWithoutProvenance_PushesNone()
    {
        this.BuildLoadAndPush(this.Image(_scratchDockerfile), provenance: false);

        Provenance(this.Reference("1.2.3")).Should().NotContain("\"SLSA\"");
    }

    [Fact]
    public void PushLoaded_OfAnImageThatWasNeverBuilt_FailsRatherThanBuildingIt()
    {
        var push = () => this._cli.PushLoaded([this.Image(_scratchDockerfile)]);

        push.Should().Throw<ProcessException>();
        this._sandbox.Tags(this.Repository).Should().BeEmpty();
    }

    [Fact]
    public void UsesContainerdImageStore_SaysWhatTheDaemonKeepsItsImagesIn()
    {
        var driver = DockerSandbox.Docker("info --format \"{{.DriverStatus}}\"");

        this._cli.UsesContainerdImageStore().Should().Be(driver.Contains("io.containerd", StringComparison.Ordinal));
    }

    [Fact]
    public void Retag_GivesTheImageMoreTagsInTheRegistry_WithTheSameDigestAndProvenance()
    {
        this.BuildLoadAndPush(this.Image(_scratchDockerfile));

        this._cli.Retag(this.Reference("1.2.3"), [this.Reference("1.3.0"), this.Reference("latest")]);

        this._sandbox.Tags(this.Repository).Should().Contain(["1.3.0", "latest"]);
        Digest(this.Reference("1.3.0")).Should().Be(Digest(this.Reference("1.2.3")));
        Digest(this.Reference("latest")).Should().Be(Digest(this.Reference("1.2.3")));
        Provenance(this.Reference("latest")).Should().Contain("\"SLSA\"", "a promoted image keeps what the candidate was built with");
    }

    [Fact]
    public void BuildAndLoadForPush_PassesTheLocalBaseImageAsTheBaseImageBuildArg()
    {
        // the Dockerfile's default base does not exist, so this only builds when the local base is passed over it
        this.BuildLoadAndPush(this.Image(), image => "scratch");

        this._sandbox.Tags(this.Repository).Should().Contain("1.2.3");
    }

    [Fact]
    public void Tag_GivesTheImageANewName()
    {
        this._cli.BuildAndLoad([this.Image()], image => "scratch");

        this._cli.Tag(this.Reference("1.2.3"), this.Reference("promoted"));

        Inspect(this.Reference("promoted"), "{{.Id}}").Should().Be(Inspect(this.Reference("1.2.3"), "{{.Id}}"));
    }

    [Fact]
    public void Push_SendsTheImageToTheRegistry_AndPullGetsItBack()
    {
        this._cli.BuildAndLoad([this.Image()], image => "scratch");
        this._cli.Tag(this.Reference("1.2.3"), this.Reference("promoted"));
        this._cli.Push(this.Reference("promoted"));
        this._sandbox.Tags(this.Repository).Should().Equal("promoted");
        DockerSandbox.Docker($"rmi {this.Reference("promoted")} {this.Reference("1.2.3")} {this.Reference("sha-abc")}");

        this._cli.Pull(this.Reference("promoted"));

        Inspect(this.Reference("promoted"), "{{.Id}}").Should().StartWith("sha256:");
    }

    [Fact]
    public void Pull_AnImageTheRegistryDoesNotHave_Fails()
    {
        var pull = () => this._cli.Pull(this.Reference("never-pushed"));

        pull.Should().Throw<ProcessException>();
    }

    [Fact]
    public void Login_RecordsTheCredentialsForTheRegistry()
    {
        this._cli.Login("someone", "secret-token", this._sandbox.Host);

        System.IO.File.ReadAllText(Path.Combine(this._sandbox.ConfigFolder, "config.json")).Should().Contain(this._sandbox.Host);
    }

    private sealed class SettingsProvider : IDockerSettingsProvider
    {
        public DockerSettings Settings { get; } = new()
        {
            PushRegistry = "unused",
            RegistryName = "unused",
            RepositoryName = "org",
            Org = "org",
            BuildTimeTags = ["sha-abc"],
        };
    }
}
