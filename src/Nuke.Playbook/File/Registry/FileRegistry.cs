using System.Collections.Concurrent;
using System.IO.Abstractions;
using Nuke.Common.IO;

namespace Nuke.Playbook.File.Registry;

internal sealed class FileRegistry : IFileRegistry
{
    private readonly ConcurrentQueue<AbsolutePath> _createdFiles = new();

    private readonly ConcurrentQueue<(AbsolutePath, string)> _deletedFiles = new();
    private readonly IFileSystem _fileSystem;

    // the first original of each file: a file changed a second time was already changed, so what that call saw is not the original
    private readonly ConcurrentDictionary<AbsolutePath, string> _modifiedFiles = new();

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
        this._modifiedFiles.TryAdd(file, original);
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

        foreach (var file in this._modifiedFiles.Keys)
        {
            if (this._modifiedFiles.TryRemove(file, out var original))
            {
                this._fileSystem.File.WriteAllText(file, original);
            }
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
