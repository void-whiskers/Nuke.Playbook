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

    // The same, and also a release that makes its software bills of materials itself: the projects are restored, which is what the bills are made from.
    public static ITargetDefinition OnlyWhenPreparingABuildOrRemakingSboms(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenDynamic(
            () => !IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.Release, BuildType.VersioningPullRequest) || Targets.SbomsAreRemade(),
            "preparing a build, or a release that makes its software bills of materials");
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

    public static ITargetDefinition OnlyWhenDotnetProjectsHaveASbom(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(
            () =>
            {
                // every item, changed or not: the bills of materials of a release are of the whole repository
                return IBase.Container.GetInstance<IBuildContext>().BuildItems.WithAction<IBuildArtifact>().Any(i => i.Actions.Any(a => a.HasProjectSbom));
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
