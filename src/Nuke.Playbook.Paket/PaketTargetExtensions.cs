using Nuke.Common;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Paket.Action;

namespace Nuke.Playbook.Paket;

public static class PaketTargetExtensions
{
    public static ITargetDefinition OnlyWhenPaketFilesToCreate(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<PaketFile>(c => c.AllPaketPackages(), $"has one or more {nameof(PaketFile)} to create");
    }

    public static ITargetDefinition OnlyWhenPaketFilesToPack(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<PaketFile>(c => c.AllPaketPackages(), $"has one or more {nameof(PaketFile)} to pack");
    }

    public static ITargetDefinition OnlyWhenPaketFilesToPush(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<PaketPackage>(c => c.ChangedPaketPackages(), $"has one or more {nameof(PaketPackage)} to push");
    }

    public static ITargetDefinition OnlyWhenPaketPackagesToPromote(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<PaketPackage>(c => c.ChangedPaketPackages(), $"has one or more {nameof(PaketPackage)} to promote");
    }
}
