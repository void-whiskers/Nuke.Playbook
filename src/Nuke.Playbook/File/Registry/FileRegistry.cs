using System.Collections.Concurrent;
using System.IO.Abstractions;
using Nuke.Common.IO;

namespace Nuke.Playbook.File.Registry;

internal sealed class FileRegistry : IFileRegistry
{
    private readonly ConcurrentQueue<AbsolutePath> _createdFiles = new();

    private readonly ConcurrentQueue<(AbsolutePath, string)> _deletedFiles = new();
    private readonly IFileSystem _fileSystem;

    private readonly ConcurrentQueue<(AbsolutePath, string)> _modifiedFiles = new();

    public FileRegistry(IFileSystem fileSystem)
    {
        this._fileSystem = fileSystem;
    }

    public bool KeepFilesOnDisk { get; set; }

    public void FileCreated(AbsolutePath file)
    {
        this._createdFiles.Enqueue(file);
    }

    public void FileModified(AbsolutePath file, string original)
    {
        this._modifiedFiles.Enqueue((file, original));
    }

    public void FileDeleted(AbsolutePath file, string original)
    {
        this._deletedFiles.Enqueue((file, original));
    }

    public void ResetChanges()
    {
        // not if we don't remove files
        if (this.KeepFilesOnDisk)
            return;

        while (this._createdFiles.TryDequeue(out var created))
        {
            this._fileSystem.File.Delete(created);
        }

        while (this._modifiedFiles.TryDequeue(out (AbsolutePath file, string original) modified))
        {
            this._fileSystem.File.WriteAllText(modified.file, modified.original);
        }

        while (this._deletedFiles.TryDequeue(out (AbsolutePath file, string original) deleted))
        {
            this._fileSystem.File.WriteAllText(deleted.file, deleted.original);
        }
    }

    public void Dispose()
    {
        this.ResetChanges();
    }
}
