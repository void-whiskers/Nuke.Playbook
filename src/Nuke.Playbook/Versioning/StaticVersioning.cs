using System.Collections.Immutable;
using Nuke.Playbook.Component;

namespace Nuke.Playbook.Versioning;

internal class StaticVersioning : IComponentVersioning
{
    private readonly VersionSet _version;

    public StaticVersioning(IReadOnlyCollection<VersionedBuildItem> changedItems, VersionSet buildVersion)
    {
        ArgumentNullException.ThrowIfNull(changedItems);
        ArgumentNullException.ThrowIfNull(buildVersion);
        if (changedItems.Count > 0)
        {
            // all packages mirror the calculated build version
            this._version = buildVersion;
        }
        else
        {
            // all package have no version if there were no files changed under meta file paths
            this._version = new VersionSet
            {
                Original = buildVersion.Original,
                Updated = null,
            };
        }
    }

    public ImmutableArray<VersionedBuildItem> ApplyVersions(IEnumerable<VersionedBuildItem> items) =>
        [.. items.Select(i => i.UpdateVersion(this._version))];
}
