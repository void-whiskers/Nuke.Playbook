using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Extension;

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

    public static ITargetDefinition OnlyWhenChangedDockerImages(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<DockerImage>(c => c.AllVersionedDockerImages(), $"has one or more {nameof(DockerImage)} that are versioned");
    }

    public static IReadOnlyCollection<VersionedBuildItem<DockerImage>> AllVersionedDockerImages(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<DockerImage>();
    }
}
