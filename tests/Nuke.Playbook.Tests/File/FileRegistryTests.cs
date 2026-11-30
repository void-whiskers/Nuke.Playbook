using System.IO.Abstractions.TestingHelpers;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.File.Registry;

namespace Nuke.Playbook.Tests.File;

public class FileRegistryTests
{
    private static readonly AbsolutePath _created = (AbsolutePath)"/repo/created.txt";
    private static readonly AbsolutePath _modified = (AbsolutePath)"/repo/modified.txt";
    private static readonly AbsolutePath _deleted = (AbsolutePath)"/repo/deleted.txt";

    [Fact]
    public void ResetChanges_RemovesCreatedFilesAndRestoresModifiedAndDeletedOnes()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(_created, new MockFileData("new"));
        fileSystem.AddFile(_modified, new MockFileData("changed"));
        using var registry = new FileRegistry(fileSystem);
        registry.FileCreated(_created);
        registry.FileModified(_modified, "original");
        registry.FileDeleted(_deleted, "gone");

        registry.ResetChanges();

        fileSystem.File.Exists(_created).Should().BeFalse();
        fileSystem.File.ReadAllText(_modified).Should().Be("original");
        fileSystem.File.ReadAllText(_deleted).Should().Be("gone");
    }

    [Fact]
    public void ResetChanges_WhenKeepingFilesOnDisk_LeavesEverythingAlone()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(_created, new MockFileData("new"));
        using var registry = new FileRegistry(fileSystem) { KeepFilesOnDisk = true };
        registry.FileCreated(_created);

        registry.ResetChanges();

        fileSystem.File.Exists(_created).Should().BeTrue();
    }


    [Fact]
    public void ResetChanges_ForAFileChangedMoreThanOnce_RestoresWhatItFirstHeld()
    {
        // a project file is stamped with the version once for each build step that needs it: the second time, what it saw as the original was the first stamp
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(_modified, new MockFileData("stamped twice"));
        using var registry = new FileRegistry(fileSystem);
        registry.FileModified(_modified, "original");
        registry.FileModified(_modified, "stamped once");

        registry.ResetChanges();

        fileSystem.File.ReadAllText(_modified).Should().Be("original");
    }
    [Fact]
    public void ResetChanges_OnlyUndoesEachChangeOnce()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(_modified, new MockFileData("changed"));
        using var registry = new FileRegistry(fileSystem);
        registry.FileModified(_modified, "original");
        registry.ResetChanges();
        fileSystem.File.WriteAllText(_modified, "edited again");

        registry.ResetChanges();

        fileSystem.File.ReadAllText(_modified).Should().Be("edited again");
    }

    [Fact]
    public void Dispose_ResetsTheChanges()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(_created, new MockFileData("new"));
        var registry = new FileRegistry(fileSystem);
        registry.FileCreated(_created);

        registry.Dispose();

        fileSystem.File.Exists(_created).Should().BeFalse();
    }
}
