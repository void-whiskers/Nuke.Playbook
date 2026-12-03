using Nuke.Common;
using Nuke.Playbook.Sbom;

namespace Nuke.Playbook.Nuget;

public static class NugetTargetExtensions
{
    /// <summary>The software bills of materials package has a destination of its own in the build (Octopus), so the feed of its own is not used.</summary>
    public static ITargetDefinition OnlyWhenNoSbomDestination(this ITargetDefinition targetDefinition, INuget nuget)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(nuget);
        return targetDefinition.OnlyWhenDynamic(() => nuget is not ISbomDestination, "the build has no other place for the software bills of materials package (such as Octopus)");
    }

    public static ITargetDefinition OnlyWhenNugetCanPush(this ITargetDefinition targetDefinition, INuget nuget)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(nuget);
        return targetDefinition.OnlyWhenDynamic(() => nuget.IsServerBuild || nuget.LocalNugetPush, "is running in CI or locally (--LocalNugetPush)");
    }
}
