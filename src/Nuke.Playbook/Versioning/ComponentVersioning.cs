using System.Collections.Immutable;
using Nuke.Playbook.Component;

namespace Nuke.Playbook.Versioning;

internal class ComponentVersioning : IComponentVersioning
{
    private readonly VersionSet _buildVersion;
    private readonly IReadOnlyCollection<VersionedBuildItem> _changedItems;

    public ComponentVersioning(IReadOnlyCollection<VersionedBuildItem> changedItems, VersionSet buildVersion)
    {
        this._changedItems = changedItems;
        this._buildVersion = buildVersion;
    }

    public ImmutableArray<VersionedBuildItem> ApplyVersions(IEnumerable<VersionedBuildItem> items)
    {
        var versionAtBuildTime = this._buildVersion.VersionAtBuildTime;

        return [
            ..items.Select(i =>
            {
                if (this._changedItems.Contains(i))
                {
                    // add in the version bump for this build
                    var newPackageVersion = i.Version.Original
                        .ApplyBump(this._buildVersion.Diff ?? throw new InvalidOperationException("A changed component needs a version bump, but the build version has not changed"))
                        .Change(build: versionAtBuildTime.Build, prerelease: versionAtBuildTime.Prerelease);

                    return i.UpdateVersion(newPackageVersion);
                }

                return i;
            })
        ];
    }
}
