using System.Collections.Immutable;
using JetBrains.Annotations;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Component;

[PublicAPI]
public class VersionedBuildItem<T> : VersionedBuildItemBase
{
    public required IReadOnlyCollection<T> Actions { get; init; }
}

[PublicAPI]
public class VersionedBuildItem : VersionedBuildItemBase
{
    private readonly ImmutableArray<IBuildAction> _actions;

    public VersionedBuildItem(ImmutableArray<IBuildAction> actions)
    {
        this._actions = actions;
    }

    internal VersionedBuildItem UpdateVersion(VersionSet version) => new VersionedBuildItem(this._actions)
    {
        ItemFolder = this.ItemFolder,
        Name = this.Name,
        Version = version,
    };

    internal VersionedBuildItem UpdateVersion(Version version) => new VersionedBuildItem(this._actions)
    {
        ItemFolder = this.ItemFolder,
        Name = this.Name,
        Version = new VersionSet
        {
            Original = this.Version.Original,
            Updated = version
        },
    };

    public bool HasAction<T>() where T : class, IBuildAction
    {
        return this._actions.OfType<T>().Any();
    }

    public bool HasAction<T>(Func<T, bool> predicate) where T : class, IBuildAction
    {
        return this._actions.OfType<T>().Where(predicate).Any();
    }

    internal VersionedBuildItem<T> GetVersionedItemWithActions<T>() where T : class, IBuildAction
    {
        return new VersionedBuildItem<T>
        {
            Actions = this.ExtractActions<T>(),
            ItemFolder = this.ItemFolder,
            Version = this.Version,
            Name = this.Name
        };
    }


    public IReadOnlyCollection<T> ExtractActions<T>() where T : class, IBuildAction
    {
        return this._actions.OfType<T>().ToArray();
    }
}
