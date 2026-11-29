using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Changes;

internal static class ComponentVersionExtensions
{
    /// <summary>
    /// Maps build items to one <see cref="ComponentVersion"/> each (not per-artifact) - artifact-less
    /// components (e.g. a plain DotNet assembly that's versioned but never produces a package/image) still get
    /// an entry with an empty Artifacts list, so they still show up in the PR comment / release notes
    /// component tables. Items carrying an <see cref="IUnversioned"/> action are skipped entirely.
    /// </summary>
    public static IReadOnlyCollection<ComponentVersion> ToComponentVersions(this IEnumerable<VersionedBuildItem> items, BuildType buildType) =>
        items
            .Where(i => !i.HasAction<IUnversioned>())
            .Select(item => new ComponentVersion
            {
                Name = item.Name,
                BaseVersion = item.Version.Original.ToString(),
                UpdatedVersion = (buildType == BuildType.VersioningPullRequest || buildType == BuildType.Release ? item.Version.Updated?.ReleaseVersion() : item.Version.Updated)?.ToString(),
                Artifacts = item.ExtractActions<IBuildArtifact>()
                    .Select(artifact => new ComponentArtifact
                    {
                        Name = artifact.Name,
                        Type = artifact.FriendlyType,
                        Reference = artifact.FullyQualifiedName,
                        Emoji = artifact.Emoji,
                    })
                    .ToList(),
            })
            .ToList();
}
