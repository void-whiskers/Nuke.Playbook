namespace Nuke.Playbook.Docker;

/// <summary>
/// Replaces DockerContext.GetLocalBase + its static LocalBaseCache dictionary - resolving which
/// build item's DockerImage a "local base" reference (an app image's LocalBase, set from its
/// build.toml) points at, memoized per build since the same name can be looked up many times.
/// </summary>
public interface ILocalBaseImageResolver
{
    /// <summary>
    /// Returns "{fullyQualifiedName}:{version}" for the base image named by actionLocalBase, or null
    /// if actionLocalBase is blank or no matching base image was found this build.
    /// </summary>
    string? Resolve(string? actionLocalBase);
}
