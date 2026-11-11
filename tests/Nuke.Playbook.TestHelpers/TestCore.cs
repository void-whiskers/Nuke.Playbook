using System.Collections.Immutable;
using System.IO.Abstractions;
using Nuke.Playbook.Component;
using Nuke.Playbook.File.Registry;

namespace Nuke.Playbook.TestHelpers;

/// <summary>
/// The core services tests need real instances of, which the core library keeps internal: handed out as their public interfaces so
/// the plugin test libraries need no access to the core's internals.
/// </summary>
public static class TestCore
{
    /// <summary>The real file registry over <paramref name="fileSystem"/>; dispose it to put changed files back.</summary>
    public static IFileRegistry FileRegistry(IFileSystem fileSystem, bool keepFilesOnDisk = false) =>
        new FileRegistry(fileSystem) { KeepFilesOnDisk = keepFilesOnDisk };

    /// <summary>The build items of a build, as the context holds them once they are made.</summary>
    public static IBuildItemsCollection Items(params VersionedBuildItem[] items) =>
        new BuildItemsCollection(ImmutableArray.Create(items));
}
