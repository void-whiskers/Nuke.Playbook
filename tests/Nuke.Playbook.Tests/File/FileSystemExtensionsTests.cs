using System.IO.Abstractions;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.File;
using Nuke.Playbook.File.Content;

namespace Nuke.Playbook.Tests.File;

public sealed class FileSystemExtensionsTests : IDisposable
{
    private readonly FileSystem _fileSystem = new();
    private readonly AbsolutePath _root = (AbsolutePath)Path.Combine(Path.GetTempPath(), $"playbook-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (this._fileSystem.Directory.Exists(this._root))
        {
            this._fileSystem.Directory.Delete(this._root, recursive: true);
        }
    }

    [Fact]
    public void SafeWriteAllText_WhenParentDirectoriesAreMissing_CreatesThemAndWritesTheFile()
    {
        var file = this._root / "runBeforeUp" / "db_verify" / "script.sql";

        this._fileSystem.SafeWriteAllText(file, "select 1");

        this._fileSystem.File.ReadAllText(file).Should().Be("select 1");
    }

    [Fact]
    public void WriteToDisk_WhenParentDirectoriesAreMissing_CreatesThemAndWritesTheFile()
    {
        var file = this._root / ".deployment" / "paket.template";

        "id Lib".AsFileContents().WriteToDisk(this._fileSystem, file);

        this._fileSystem.File.ReadAllText(file).Should().Be("id Lib");
    }

    [Fact]
    public async Task SafeWriteAllTextAsync_WhenParentDirectoriesAreMissing_CreatesThemAndWritesTheFile()
    {
        var file = this._root / "a" / "b" / "script.sql";

        await this._fileSystem.SafeWriteAllTextAsync(file, "select 2");

        (await this._fileSystem.File.ReadAllTextAsync(file)).Should().Be("select 2");
    }

    [Fact]
    public void SafeWriteAllText_WhenTheFileExists_OverwritesIt()
    {
        var file = this._root / "script.sql";
        this._fileSystem.SafeWriteAllText(file, "old");

        this._fileSystem.SafeWriteAllText(file, "new");

        this._fileSystem.File.ReadAllText(file).Should().Be("new");
    }
}
