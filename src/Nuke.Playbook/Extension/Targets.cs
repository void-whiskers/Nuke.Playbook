using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Extension;

public static class Targets
{
    // real per-build state, reached via a static field the same way IBase.PluginContext is - see
    // IBase.TargetGraphState/Extension/TargetGraphState.cs for why this can't be a container
    // resolve either (Extends() runs while Nuke is still building the target graph, before any
    // plugin has registered anything).
    internal static bool HasSubTargets(Target target) => IBase.TargetGraphState.HasSubTargets(target);

    internal static void Voidable(Target target) => IBase.TargetGraphState.Voidable(target);

    internal static void Prevent(Target target) => IBase.TargetGraphState.Prevent(target);

    internal static void Extended(Target target) => IBase.TargetGraphState.Extended(target);

    public static ITargetDefinition Extends(this ITargetDefinition targetDefinition, Target target)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        Extended(target);
        return targetDefinition.Inherit(target).TriggeredBy(target).DependsOn(target);
    }

    public static ITargetDefinition OnlyWhenHasAction<T>(this ITargetDefinition targetDefinition, Func<IBuildContext, IReadOnlyCollection<VersionedBuildItem<T>>> selector, string message) where T : class, IBuildAction
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => selector(IBase.Container.GetInstance<IBuildContext>()).Count != 0, message);
    }

    public static ITargetDefinition OnlyWhenHasAnyAction<T1, T2>(this ITargetDefinition targetDefinition, Func<IBuildContext, IReadOnlyCollection<VersionedBuildItem<T1>>> selector1,
        Func<IBuildContext, IReadOnlyCollection<VersionedBuildItem<T2>>> selector2, string message)
        where T1 : BuildAction where T2 : class, IBuildAction
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => selector1(IBase.Container.GetInstance<IBuildContext>()).Count != 0 || selector2(IBase.Container.GetInstance<IBuildContext>()).Count != 0, message);
    }

    public static ITargetDefinition OnlyWhenHasActionOr<T>(this ITargetDefinition targetDefinition, Func<IBuildContext, IReadOnlyCollection<VersionedBuildItem<T>>> selector, Func<bool> orValue, string message) where T : class, IBuildAction
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => selector(IBase.Container.GetInstance<IBuildContext>()).Count != 0 || orValue(), message);
    }

    public static ITargetDefinition OnlyWhenHasActionAnd<T>(this ITargetDefinition targetDefinition, Func<IBuildContext, IReadOnlyCollection<VersionedBuildItem<T>>> selector, Func<bool> andValue, string message)
        where T : class, IBuildAction
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => selector(IBase.Container.GetInstance<IBuildContext>()).Count != 0 && andValue(), message);
    }

    // ---- reasons a target is skipped, named so a target definition reads as a list of conditions ----

    public static ITargetDefinition OnlyWhenHasSteps(this ITargetDefinition targetDefinition, Target steps, string stepName)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => HasSubTargets(steps), $"has {stepName} steps to run");
    }

    public static ITargetDefinition OnlyWhenRunningInCi(this ITargetDefinition targetDefinition, INukeBuild build)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(build);
        return targetDefinition.OnlyWhenDynamic(() => build.IsServerBuild, "is running in CI");
    }

    public static ITargetDefinition OnlyWhenNotAVersioningPullRequest(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => !IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.VersioningPullRequest), "not versioning pull request");
    }

    public static ITargetDefinition OnlyWhenAVersioningPullRequest(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.VersioningPullRequest), "is a versioning pull request");
    }

    public static ITargetDefinition OnlyWhenARelease(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.Release), "is a release build");
    }

    /// <summary>
    /// Software bills of materials are made for release candidates in CI, and only when the build definition asked for them (IBuild.WithSbom). A local build
    /// makes them, whatever the branch is, only with --localSbom: it is there to try them out.
    /// </summary>
    public static ITargetDefinition OnlyWhenSbomsAreMade(this ITargetDefinition targetDefinition, IBase build)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(build);
        return targetDefinition.OnlyWhenDynamic(
            () => SbomsAreMade(build),
            "software bills of materials are on (WithSbom), and this is a release candidate build in CI or a local build with --localSbom");
    }

    /// <summary>Whether this build makes software bills of materials: see <see cref="OnlyWhenSbomsAreMade"/>.</summary>
    public static bool SbomsAreMade(IBase build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return IBase.Container.GetInstance<IBuildContext>() is { IncludeSbom: true } context
               && (build.IsServerBuild ? context.IsBuildType(BuildType.ReleaseCandidate) : build.LocalSbom);
    }

    /// <summary>
    /// The release promotes the candidate's bills of materials package, and attaches what is in it, when the build definition asked for them (IBuild.WithSbom) and the
    /// candidate pushed the package (it recorded its version).
    /// </summary>
    public static ITargetDefinition OnlyWhenSbomsAreAttached(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(
            () => IBase.Container.GetInstance<IBuildContext>() is { IncludeSbom: true, SbomPackageVersion: not null } context && context.IsBuildType(BuildType.Release),
            "software bills of materials are on (WithSbom), this is a release build, and the release candidate pushed its bills of materials package");
    }

    /// <summary>
    /// The release makes the bills of materials it attaches itself, for the whole repository, when the build definition asked for them (IBuild.WithSbom) and the
    /// candidate did not push a package to take them from (nothing uses it, so it went nowhere).
    /// </summary>
    public static ITargetDefinition OnlyWhenSbomsAreRemade(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(SbomsAreRemade, "software bills of materials are on (WithSbom), this is a release build, and the release candidate pushed no bills of materials package");
    }

    /// <summary>Whether this release makes its bills of materials itself: see <see cref="OnlyWhenSbomsAreRemade"/>.</summary>
    public static bool SbomsAreRemade() =>
        IBase.Container.GetInstance<IBuildContext>() is { IncludeSbom: true, SbomPackageVersion: null } context && context.IsBuildType(BuildType.Release);

    public static ITargetDefinition OnlyWhenNotARelease(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(() => !IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.Release), "not a release build (a release promotes the packages already pushed)");
    }

    public static ITargetDefinition OnlyWhenAWorkflowBuild(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.OnlyWhenDynamic(
            () => IBase.Container.GetInstance<IBuildContext>().IsBuildType(BuildType.PullRequest, BuildType.VersioningPullRequest, BuildType.Release, BuildType.ReleaseCandidate),
            "is a pull request, versioning pull request, release candidate or release build");
    }

    // resolves T from the DI container internally - the target body only ever sees the resolved
    // service, never the container/Services itself.
    public static ITargetDefinition ExecutesFromDi<T>(this ITargetDefinition targetDefinition, Action<T> execute)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.Executes(() => execute(IBase.Container.GetInstance<T>()));
    }

    public static ITargetDefinition ExecutesFromDi<T>(this ITargetDefinition targetDefinition, Func<T, Task> execute)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        return targetDefinition.Executes(() => execute(IBase.Container.GetInstance<T>()));
    }
}
