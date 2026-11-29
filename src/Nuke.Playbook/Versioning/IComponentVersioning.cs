using System.Collections.Immutable;
using Nuke.Playbook.Component;

namespace Nuke.Playbook.Versioning;

internal interface IComponentVersioning
{
    ImmutableArray<VersionedBuildItem> ApplyVersions(IEnumerable<VersionedBuildItem> items);
}
