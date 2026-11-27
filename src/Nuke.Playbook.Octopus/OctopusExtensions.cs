using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Octopus.Action;

namespace Nuke.Playbook.Octopus;

// pure query extensions over IBuildContext/ITargetDefinition - no state, so these stay static
// rather than moving into a service.
internal static class OctopusExtensions
{

    public static IReadOnlyCollection<VersionedBuildItem<DeploymentPackage>> ChangedDeploymentPackages(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DeploymentPackage>();
    }
}
