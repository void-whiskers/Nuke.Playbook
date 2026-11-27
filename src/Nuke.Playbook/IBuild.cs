using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using SimpleInjector;

namespace Nuke.Playbook;

public interface IBuild
{
    IBuild WithArt<T>()
        where T : IArtGallery, new();

    IBuild WithStaticVersioning();

    /// <summary>Runs the build against this directory instead of the Nuke root directory.</summary>
    IBuild WithRootDirectory(AbsolutePath rootDirectory);

    /// <summary>Replaces the real file system for the whole build.</summary>
    IBuild WithFileSystem(IFileSystem fileSystem);

    /// <summary>Pins the tone of the automated PR comments, which is otherwise picked at random per build.</summary>
    IBuild WithTone(Tone tone);

    /// <summary>
    /// Adds a plugin that runs after every plugin generated onto the build definition, so it can replace
    /// anything they registered.
    /// </summary>
    IBuild WithPlugin(Type plugin, Action<Container, IPluginContext> registration);

    int Run<T>()
        where T : Playbook, new();

    int Run<T>(PlaybookTarget target)
        where T : Playbook, new();
}
