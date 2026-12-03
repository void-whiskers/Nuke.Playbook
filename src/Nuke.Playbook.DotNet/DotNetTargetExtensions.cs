using Nuke.Common;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.DotNet;

public static class DotNetTargetExtensions
{
    // Setup is shared by every workflow, including the promote workflow (which builds nothing) and the versioning pull request (which only records
    // the version about to be released): the steps that prepare the projects for a build belong to neither.
    public static ITargetDefinition OnlyWhenPreparingABuild(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenDynamic(
            () => !IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.Release, BuildType.VersioningPullRequest),
            "preparing a build, not promoting or recording a version");
    }

    public static ITargetDefinition OnlyWhenDotnetProjectsToVersion(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DotnetCompilation>(c => c.ChangedCompiledVersionedProjects(), $"has one or more {nameof(DotnetCompilation)} that are versioned");
    }

    public static ITargetDefinition OnlyWhenDotnetProjectsToBuild(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasActionOr<DotnetCompilation>(c => c.ChangedCompiledVersionedProjects(),
            () => IBase.Container.GetInstance<IDotNetSolutionState>().BuildSolutionPath != null,
            $"has one or more {nameof(DotnetCompilation)} that are versioned");
    }

    public static ITargetDefinition OnlyWhenDotnetProjectsToPublish(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DotnetPublish>(c => c.ChangedPublishProjects(), $"has one or more {nameof(DotnetPublish)} that are versioned");
    }

    public static ITargetDefinition OnlyWhenDotnetProjectsHaveASbom(this ITargetDefinition targetDefinition, IDotNet dotnet)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(dotnet);
        return targetDefinition.OnlyWhenDynamic(
            () =>
            {
                var items = IBase.Container.GetInstance<IBuildContext>().BuildItems;
                return (dotnet.LocalSbom && !dotnet.IsServerBuild ? items : items.OnlyChanged()).WithAction<IBuildArtifact>().Any(i => i.Actions.Any(a => a.HasProjectSbom));
            },
            "has one or more packages or applications to make a software bill of materials of");
    }

    public static ITargetDefinition OnlyWhenDotnetProjectsToPack(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DotnetPack>(c => c.ChangedPackableProjects(), $"has one or more {nameof(DotnetPack)} that are versioned");
    }

    public static ITargetDefinition OnlyWhenDotnetUnitTests(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasActionAnd<DotnetUnitTest>(c => c.AllUnitTestProjects(),
            () => IBase.Container.GetInstance<IDotNetSolutionState>().UnitTestSolutionPath != null,
            $"has one or more {nameof(DotnetUnitTest)}");
    }

    public static ITargetDefinition OnlyWhenDotnetIntegrationTests(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasActionAnd<DotnetIntegrationTest>(c => c.AllIntegrationTestProjects(),
            () => IBase.Container.GetInstance<IDotNetSolutionState>().IntegrationTestSolutionPath != null,
            $"has one or more {nameof(DotnetIntegrationTest)}");
    }

    public static ITargetDefinition OnlyWhenDotNetPackagesToPromote(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DotnetPack>(c => c.PromotableDotNetPackages(), $"has one or more {nameof(DotnetPack)} to promote");
    }
}
