using Nuke.Common;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Octopus.Action;

namespace Nuke.Playbook.Octopus;

public static class OctopusTargetExtensions
{
    public static ITargetDefinition OnlyWhenOctopusCanRun(this ITargetDefinition targetDefinition, IOctopusDeployment octopus)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenDynamic(() => octopus.IsServerBuild || octopus.LocalOctopus, "is running in CI or locally (--localOctopus)");
    }

    public static ITargetDefinition OnlyWhenOctopusReleasesToCreate(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<OctopusRelease>(c => c.BuildItems.WithAction<OctopusRelease>(), "has one or more octopus releases to create");
    }

    public static ITargetDefinition OnlyWhenChangedDeploymentPackages(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DeploymentPackage>(c => c.ChangedDeploymentPackages(), $"has one or more {nameof(DeploymentPackage)} that are versioned");
    }
}
