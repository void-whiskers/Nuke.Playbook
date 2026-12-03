using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.File;

namespace Nuke.Playbook.Internal;

/// <summary>
/// Backs IBase.PluginContext. Built directly from BuildInitOptions inside IBase.Initialise, before
/// the container exists - deliberately its own object, not a pre-lock view onto IBuildContext.
/// IBuildContext isn't constructed until IBase.CoreBoot runs and is only ever reachable through DI
/// from then on; this exists so each plugin's Register (run from CoreBoot, while registration is
/// still open and nothing can be resolved) has something to read TempDir/Title/StaticVersioning/Tone from.
/// </summary>
internal sealed class PluginContext : IPluginContext
{
    private readonly Lazy<AbsolutePath> _lazyTempDir;

    public PluginContext(AbsolutePath rootDirectory, string title, bool staticVersioning, string? sbomPackageId, IFileSystem fileSystem, Tone? tone = null)
    {
        this.RootDirectory = rootDirectory;
        this.Title = title;
        this.StaticVersioning = staticVersioning;
        this.SbomPackageId = sbomPackageId;
        this.Tone = tone ?? TonePicker.Pick(Random.Shared, DateTime.UtcNow);
        this.FileSystem = fileSystem;
        this._lazyTempDir = new Lazy<AbsolutePath>(() =>
        {
            var dir = rootDirectory / ".build_temp";
            fileSystem.CreateOrCleanDirectory(dir);
            return dir;
        });
    }

    public AbsolutePath RootDirectory { get; }
    public AbsolutePath TempDir => this._lazyTempDir.Value;
    public string Title { get; }
    public bool StaticVersioning { get; }
    public string? SbomPackageId { get; }
    public bool IncludeSbom => this.SbomPackageId != null;
    public Tone Tone { get; }
    public IFileSystem FileSystem { get; }
}
