using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Cli;
using Serilog;

namespace Nuke.Playbook.Docker.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class ImageArchives : IImageArchives, IDisposable
{
    private readonly IBuildContext _buildContext;
    private readonly IDockerCli _cli;
    private readonly IFileSystem _fileSystem;
    private readonly Dictionary<string, AbsolutePath> _saved = new(StringComparer.Ordinal);
    private readonly List<AbsolutePath> _files = [];

    public ImageArchives(IBuildContext buildContext, IDockerCli cli, IFileSystem fileSystem)
    {
        this._buildContext = buildContext;
        this._cli = cli;
        this._fileSystem = fileSystem;
    }

    private AbsolutePath Folder => this._buildContext.TempDir / "docker" / "image-cache";

    public AbsolutePath Get(string image, bool pullFirst)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(image);

        if (this._saved.TryGetValue(image, out var archive))
        {
            return archive;
        }

        this._fileSystem.Directory.CreateDirectory(this.Folder);
        archive = this.Folder / FileName(image);

        if (pullFirst)
        {
            this._cli.Pull(image);
        }

        // remembered before it is written: a save that fails half way leaves a file to remove as well
        this._files.Add(archive);
        this._cli.Save(image, archive);
        this._saved[image] = archive;
        return archive;
    }

    // the build ends with the container being disposed, so the archives go whether it passed or failed
    public void Dispose()
    {
        foreach (var file in this._files.Where(f => this._fileSystem.File.Exists(f)))
        {
            this._fileSystem.File.Delete(file);
        }

        if (this._fileSystem.Directory.Exists(this.Folder) && !this._fileSystem.Directory.EnumerateFileSystemEntries(this.Folder).Any())
        {
            this._fileSystem.Directory.Delete(this.Folder);
        }

        Log.Debug("Removed {count} saved image archives", this._files.Count);
        this._files.Clear();
        this._saved.Clear();
    }

    // an image reference is registry/org/name:tag, which is not a file name
    private static string FileName(string image)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars().Concat(['/', '\\', ':']).ToHashSet();
        return $"{string.Concat(image.Select(c => invalid.Contains(c) ? '_' : c))}.tar";
    }
}
