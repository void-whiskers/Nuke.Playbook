using Nuke.Common.IO;

namespace Nuke.Playbook.File.Registry;

public interface IFileRegistry : IDisposable
{
    bool KeepFilesOnDisk { get; set; }
    void FileCreated(AbsolutePath file);
    void ResetChanges();
    void FileModified(AbsolutePath file, string original);
    void FileDeleted(AbsolutePath file, string original);
}
