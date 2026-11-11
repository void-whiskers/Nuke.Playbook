using Nuke.Common;

namespace Nuke.Playbook.Nuget;

public static class NugetTargetExtensions
{
    public static ITargetDefinition OnlyWhenNugetCanPush(this ITargetDefinition targetDefinition, INuget nuget)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(nuget);
        return targetDefinition.OnlyWhenDynamic(() => nuget.IsServerBuild || nuget.LocalNugetPush, "is running in CI or locally (--LocalNugetPush)");
    }
}
