using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Customisation.Art;

/// <summary>Which <see cref="ArtChoice"/> suits a build.</summary>
internal static class ArtChoices
{
    /// <param name="buildType">What the build is.</param>
    /// <param name="version">The version the build is at; a release with a patch number is a hotfix.</param>
    public static ArtChoice For(BuildType buildType, Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return buildType switch
        {
            BuildType.Branch or BuildType.PullRequest or BuildType.ReleaseCandidate => ArtChoice.Standard,
            BuildType.VersioningPullRequest => ArtChoice.ReleaseNotes,
            BuildType.Release => version.Patch != 0 ? ArtChoice.Hotfix : ArtChoice.Release,
            BuildType.HotFixBump => ArtChoice.HotfixBump,
            BuildType.MajorBump => ArtChoice.MajorBump,
            _ => throw new ArgumentOutOfRangeException(nameof(buildType), buildType, "There is no art for this kind of build"),
        };
    }
}
