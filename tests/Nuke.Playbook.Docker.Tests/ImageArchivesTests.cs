using System.Collections.Generic;
using System.IO.Abstractions.TestingHelpers;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

// The images of a build are saved once however many things read them, and the files are gone when the build is
public class ImageArchivesTests
{
    private readonly MockFileSystem _fileSystem = new();
    private readonly FakeBuildContext _context = new();
    private readonly SavingCli _cli;

    public ImageArchivesTests() => this._cli = new SavingCli(this._fileSystem);

    private ImageArchives Archives() => new(this._context, this._cli, this._fileSystem);

    [Fact]
    public void Get_SavesTheImageOnce_HoweverManyThingsAskForIt()
    {
        using var archives = this.Archives();

        var first = archives.Get("registry/org/web:1.1.0-rc.1", pullFirst: false);
        var second = archives.Get("registry/org/web:1.1.0-rc.1", pullFirst: false);

        second.Should().Be(first);
        this._cli.Calls.Should().Equal("save registry/org/web:1.1.0-rc.1");
        this._fileSystem.File.Exists(first).Should().BeTrue();
    }

    [Fact]
    public void Get_PutsTheArchiveWhereNoBillOfMaterialsIsCollectedFrom_UnderANameThatIsAFileName()
    {
        using var archives = this.Archives();
        var archive = archives.Get("registry/org/web:1.1.0-rc.1", pullFirst: false);

        archive.Name.Should().MatchRegex(@"^registry_org_web_1\.1\.0-rc\.1-[0-9A-F]{8}\.tar$");
        archive.ToString().Should().Contain("docker").And.NotContain("sbom");
    }

    [Fact]
    public void Get_TwoReferencesThatOnlyDifferWhereACharacterBecomesAnUnderscore_AreTwoFiles()
    {
        using var archives = this.Archives();

        var first = archives.Get("registry/org/a_b:1.0", pullFirst: false);
        var second = archives.Get("registry/org/a/b:1.0", pullFirst: false);

        second.Should().NotBe(first, "the second save must not replace the first, which is still needed");
        this._fileSystem.File.Exists(first).Should().BeTrue();
        this._fileSystem.File.Exists(second).Should().BeTrue();
    }

    [Fact]
    public void Get_PullsAnImageThatIsNotLocalBeforeSavingIt_OnlyWhenAsked()
    {
        using var archives = this.Archives();

        archives.Get("registry/org/web:1.0.0", pullFirst: true);
        archives.Get("registry/org/api:1.1.0-rc.1", pullFirst: false);

        this._cli.Calls.Should().Equal("pull registry/org/web:1.0.0", "save registry/org/web:1.0.0", "save registry/org/api:1.1.0-rc.1");
    }

    [Fact]
    public void Release_RemovesTheArchiveOfThatImage_AndNoOther_AndLetsItBeSavedAgain()
    {
        using var archives = this.Archives();
        var web = archives.Get("registry/org/web:1.0.0", pullFirst: false);
        var api = archives.Get("registry/org/api:1.0.0", pullFirst: false);

        archives.Release("registry/org/web:1.0.0");

        this._fileSystem.File.Exists(web).Should().BeFalse();
        this._fileSystem.File.Exists(api).Should().BeTrue();
        archives.Get("registry/org/web:1.0.0", pullFirst: false);
        this._cli.Calls.Should().Equal("save registry/org/web:1.0.0", "save registry/org/api:1.0.0", "save registry/org/web:1.0.0");
    }

    [Fact]
    public void Release_OfAnImageThatWasNeverSaved_DoesNothing()
    {
        using var archives = this.Archives();

        var act = () => archives.Release("registry/org/web:1.0.0");

        act.Should().NotThrow();
    }

    [Fact]
    public void Dispose_RemovesEveryArchiveSaved_AndTheFolderTheyWereIn()
    {
        using var archives = this.Archives();
        archives.Get("registry/org/web:1.0.0", pullFirst: false);
        archives.Get("registry/org/api:1.0.0", pullFirst: false);

        archives.Dispose();

        this._fileSystem.AllFiles.Should().NotContain(file => file.EndsWith(".tar", System.StringComparison.Ordinal));
        this._fileSystem.AllDirectories.Should().NotContain(directory => directory.EndsWith("image-cache", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Dispose_RemovesTheFileOfASaveThatFailedPartWay()
    {
        this._cli.FailSaves = true;
        using var archives = this.Archives();

        var act = () => archives.Get("registry/org/web:1.0.0", pullFirst: false);
        act.Should().Throw<System.InvalidOperationException>();
        archives.Dispose();

        this._fileSystem.AllFiles.Should().NotContain(file => file.EndsWith(".tar", System.StringComparison.Ordinal));
    }

    // writes the file a real save would, so there is something to remove
    private sealed class SavingCli : IDockerCli
    {
        private readonly MockFileSystem _files;

        public SavingCli(MockFileSystem files) => this._files = files;

        public bool FailSaves { get; set; }

        public List<string> Calls { get; } = [];

        public void Pull(string image) => this.Calls.Add($"pull {image}");

        public void Save(string image, AbsolutePath archive)
        {
            this.Calls.Add($"save {image}");
            this._files.AddFile(archive, new MockFileData("archive"));
            if (this.FailSaves)
            {
                throw new System.InvalidOperationException("docker save failed");
            }
        }

        public void Login(string username, string token, string registryName) => throw new System.NotSupportedException();

        public void BuildAndLoad<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, System.Func<T, string?>? resolveLocalBase = null)
            where T : DockerImage => throw new System.NotSupportedException();

        public void BuildAndLoadForPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, System.Func<T, string?>? resolveLocalBase, bool provenance)
            where T : DockerImage => throw new System.NotSupportedException();

        public void PushLoaded<T>(IReadOnlyCollection<VersionedBuildItem<T>> images)
            where T : DockerImage => throw new System.NotSupportedException();

        public bool UsesContainerdImageStore() => throw new System.NotSupportedException();

        public void Retag(string sourceImage, IReadOnlyCollection<string> targetImages) => throw new System.NotSupportedException();

        public void GenerateSbom(AbsolutePath archive, AbsolutePath outputFile, string name, string version) => throw new System.NotSupportedException();

        public void Tag(string sourceImage, string targetImage) => throw new System.NotSupportedException();

        public void Push(string image) => throw new System.NotSupportedException();
    }
}
