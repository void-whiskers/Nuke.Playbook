using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Octopus.Internal;

// pure query over the build type - no state, so it stays static rather than moving into a service.
internal static class OctopusChannels
{
    /// <summary>The Octopus channel a build's releases go to; empty for a build that never creates a release.</summary>
    public static string For(BuildType buildType) => buildType switch
    {
        BuildType.Branch or BuildType.PullRequest => "00.Development",
        BuildType.ReleaseCandidate => "01.Releases",
        BuildType.Release => "02.Production",
        _ => string.Empty,
    };
}
