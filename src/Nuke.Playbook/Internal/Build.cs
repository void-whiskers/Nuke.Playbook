using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Extension;
using SimpleInjector;

namespace Nuke.Playbook.Internal;

[SuppressMessage("Naming", "CA1724", Justification = "Build is the public entry point (Build.For(...)); the clash is only with the unrelated Microsoft.Build namespace")]
public class Build : IBuild
{
    private readonly string _name;
    private readonly List<PluginRegistration> _plugins = [];
    private IFileSystem? _fileSystem;
    private IArtGallery _gallery = ArtGallery.Default;
    private AbsolutePath? _rootDirectory;
    private bool _staticVersioning;
    private string? _sbomPackageId;
    private Tone? _tone;

    private Build(string name)
    {
        this._name = name;
    }

    public IBuild WithArt<T>()
        where T : IArtGallery, new()
    {
        this._gallery = new T();
        return this;
    }

    public IBuild WithStaticVersioning()
    {
        this._staticVersioning = true;
        return this;
    }

    public IBuild WithSbom(string packageId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        this._sbomPackageId = packageId;
        return this;
    }

    public IBuild WithRootDirectory(AbsolutePath rootDirectory)
    {
        this._rootDirectory = rootDirectory;
        return this;
    }

    public IBuild WithFileSystem(IFileSystem fileSystem)
    {
        this._fileSystem = fileSystem;
        return this;
    }

    public IBuild WithTone(Tone tone)
    {
        this._tone = tone;
        return this;
    }

    // Adds a plugin that runs after every plugin generated onto the build definition, so it can replace anything they registered. Only the end-to-end tests do.
    internal IBuild WithAdditionalPlugin(Type plugin, Action<Container, IPluginContext> registration)
    {
        this._plugins.Add(new PluginRegistration(plugin, registration));
        return this;
    }

    public int Run<T>()
        where T : Playbook, new() =>
        this.Run<T>(PlaybookTarget.FullBuild);

    public int Run<T>(PlaybookTarget target)
        where T : Playbook, new()
    {
        IBase.Initialise(new BuildInitOptions
        {
            Name = this._name,
            Gallery = this._gallery,
            StaticVersioning = this._staticVersioning,
            SbomPackageId = this._sbomPackageId,
            RootDirectory = this._rootDirectory ?? NukeBuild.RootDirectory,
            FileSystem = this._fileSystem,
            Tone = this._tone,
            AdditionalPlugins = this._plugins,
        });

        return Playbook.Run<T>(target);
    }

    public static IBuild For(string name)
    {
        return new Build(name);
    }
}
