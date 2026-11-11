using System.Collections.Immutable;
using Nuke.Common.IO;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Component;

public class BuildItem
{
    public BuildItem(ImmutableArray<IBuildAction> actions)
    {
        this.Actions = actions;
    }

    public required AbsolutePath ItemFolder { get; init; }
    public required string Name { get; init; }

    public ImmutableArray<IBuildAction> Actions { get; }

    internal VersionedBuildItem AsVersioned(VersionSet version)
    {
        return new VersionedBuildItem(this.Actions)
        {
            ItemFolder = this.ItemFolder,
            Version = version,
            Name = this.Name,
        };
    }
}
