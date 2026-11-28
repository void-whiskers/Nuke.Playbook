using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.DotNet.Action;

namespace Nuke.Playbook.DotNet;

// pure query extensions over IBuildContext/ITargetDefinition - no state, so these stay static rather
// than moving into DotNetSettings/a service.
internal static class DotNetExtensions
{

    public static IReadOnlyCollection<VersionedBuildItem<DotnetCompilation>> AllCompiledProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.WithAction<DotnetCompilation>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetAnalyser>> AllAnalyserProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.WithAction<DotnetAnalyser>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetCompilation>> ChangedCompiledVersionedProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DotnetCompilation>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetUnitTest>> AllUnitTestProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.WithAction<DotnetUnitTest>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetIntegrationTest>> AllIntegrationTestProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.WithAction<DotnetIntegrationTest>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetPublish>> ChangedPublishProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DotnetPublish>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetPack>> ChangedPackableProjects(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DotnetPack>();
    }

    public static IReadOnlyCollection<VersionedBuildItem<DotnetPack>> PromotableDotNetPackages(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DotnetPack>().ToArray();
    }

}
