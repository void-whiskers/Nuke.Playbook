using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Docker;

// pure query extensions over IBuildContext/ITargetDefinition - no state, so these stay static
// rather than moving into DockerSettings/a service.
// Named DockerTargetExtensions (not DockerExtensions) to avoid colliding with the unrelated
// Nuke.Playbook.Docker.Meta.DockerExtensions (meta-file parsing extensions).
public static class DockerTargetExtensions
{
    public static ITargetDefinition OnlyWhenDockerCanRun(this ITargetDefinition targetDefinition, IDocker docker)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(docker);
        return targetDefinition.OnlyWhenDynamic(() => docker.IsServerBuild || docker.CanRunDockerLocally, "is running in CI, or locally with docker available");
    }

    public static ITargetDefinition OnlyWhenDockerCanPush(this ITargetDefinition targetDefinition, IDocker docker)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(docker);
        return targetDefinition.OnlyWhenDynamic(() => docker.IsServerBuild || (docker.LocalDockerPush && docker.CanRunDockerLocally), "is running in CI, or locally with docker available (--localDockerPush)");
    }

    public static ITargetDefinition OnlyWhenImagesAreScanned(this ITargetDefinition targetDefinition, IDocker docker)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);
        ArgumentNullException.ThrowIfNull(docker);
        return targetDefinition.OnlyWhenDynamic(
            () => IBase.Container.GetAllInstances<IDockerScanner>().Any() && (docker.IsServerBuild || docker.LocalDockerScan),
            "has a scanner added to the build, and is running in CI or locally with --localDockerScan");
    }

    public static ITargetDefinition OnlyWhenChangedDockerImages(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DockerImage>(c => c.AllVersionedDockerImages(), $"has one or more {nameof(DockerImage)} that are versioned");
    }

    // every image of the repository, whether or not this build changed it: a software bill of materials is made for each
    public static ITargetDefinition OnlyWhenAnyDockerImages(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DockerImage>(c => c.BuildItems.WithAction<DockerImage>(), $"has one or more {nameof(DockerImage)}");
    }

    // The registry is needed for the images that are pushed, and for the software bills of materials when they are made: those of images this build did not change
    // are made from the images as they are in the registry.
    public static ITargetDefinition OnlyWhenDockerImagesNeedTheRegistry(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenDynamic(
            () =>
            {
                var context = IBase.Container.GetInstance<IBuildContext>();
                return context.AllVersionedDockerImages().Count != 0
                       || (context.IncludeSbom && context.IsBuildType(BuildType.ReleaseCandidate) && context.BuildItems.WithAction<DockerImage>().Count != 0);
            },
            $"has one or more {nameof(DockerImage)} that are versioned, or software bills of materials to make for them");
    }

    public static IReadOnlyCollection<VersionedBuildItem<DockerImage>> AllVersionedDockerImages(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DockerImage>();
    }
}
