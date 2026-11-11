using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.File;
using Nuke.Playbook.Meta;

namespace Nuke.Playbook.DotNet.Meta;

public static class DotnetExtensions
{
    public static AbsolutePath? GetProjectFile(this MetaFileContext context, IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(context);
        return GetProjectFile(fileSystem, context.File.Directory, context.File.Name);
    }

    public static AbsolutePath? GetProjectFile(this VersionedBuildItemBase item, IFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(item);
        return GetProjectFile(fileSystem, item.ItemFolder, item.Name);
    }

    private static AbsolutePath? GetProjectFile(IFileSystem fileSystem, AbsolutePath rootFolder, string name)
    {
        return fileSystem
            .GlobFiles(rootFolder, $"{name}.*proj")
            .SingleOrDefault();
    }

    public static DotnetPublishInfo GetDotnetPublishInfo(this MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.File.Data.Get(
            "dotnet",
            n => new DotnetPublishInfo
            {
                SelfContained = n.GetBool("selfContained"),
                Runtime = n.GetString("runtime"),
                TargetFramework = n.GetString("targetFramework"),
            }) ?? new DotnetPublishInfo();
    }
}
