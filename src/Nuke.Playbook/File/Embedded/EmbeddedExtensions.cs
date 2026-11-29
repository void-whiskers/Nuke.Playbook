using System.IO.Abstractions;
using Nuke.Common.IO;

namespace Nuke.Playbook.File.Embedded;

public static class EmbeddedExtensions
{
    public static AbsolutePath WriteToDisk<T>(IFileSystem fileSystem, string name, AbsolutePath path, bool force = false)
        where T : IEmbeddedResourceMarker
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        if (fileSystem.File.Exists(path) && !force)
        {
            return path;
        }

        fileSystem.TouchFile(path, createDirectories: true);

        var content = EmbeddedResources.GetResource<T>(name);

        if (!string.Equals(content, fileSystem.File.ReadAllText(path), StringComparison.Ordinal))
        {
            fileSystem.File.WriteAllText(path, content);
        }

        return path;
    }
}
