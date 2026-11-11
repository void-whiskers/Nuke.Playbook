using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Paket.Action;

namespace Nuke.Playbook.Paket;

// pure query extensions over IBuildContext/ITargetDefinition - no state, so these stay static rather
// than moving into PaketSettings/a service.
internal static class PaketExtensions
{

    public static IReadOnlyCollection<VersionedBuildItem<PaketPackage>> ChangedPaketPackages(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<PaketPackage>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<PaketFile>> AllPaketPackages(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.WithAction<PaketFile>();
    }

}
