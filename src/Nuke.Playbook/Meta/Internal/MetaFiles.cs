using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.File;

namespace Nuke.Playbook.Meta.Internal;

internal static class MetaFiles
{
    public static MetaFileResult DiscoverMetaFiles(IFileSystem fileSystem, AbsolutePath rootPath)
    {
        var allFiles = fileSystem
            .GlobFiles(rootPath, "**/build.toml")
            .Distinct()
            .Select(f => MetaFile.Parse(fileSystem, f))
            .ToArray();

        return new MetaFileResult
        {
            ParsedFiles = allFiles.OfType<ParsedMetaFile>().ToArray(),
            FailedFiles = allFiles.OfType<FailedMetaFile>().ToArray()
        };
    }
}
