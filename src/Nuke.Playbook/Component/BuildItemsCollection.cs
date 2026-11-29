using System.Collections;
using System.Collections.Immutable;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Component;

internal class BuildItemsCollection : IBuildItemsCollection
{
    private readonly ImmutableArray<VersionedBuildItem> _items;

    public BuildItemsCollection(ImmutableArray<VersionedBuildItem> items)
    {
        this._items = items;
    }

    public IBuildItemsCollection OnlyChanged()
    {
        return new BuildItemsCollection([.. this._items.Where(i => i.Version.HasChanged)]);
    }

    public IReadOnlyCollection<VersionedBuildItem<T>> WithAction<T>() where T : class, IBuildAction
    {
        return this._items.Where(i => i.HasAction<T>())
            .Select(i => i.GetVersionedItemWithActions<T>())
            .ToArray();
    }

    public IReadOnlyCollection<VersionedBuildItem> ContainsAction<T>() where T : class, IBuildAction
    {
        return this._items.Where(i => i.HasAction<T>())
            .ToArray();
    }

    public IEnumerator<VersionedBuildItem> GetEnumerator() => ((IEnumerable<VersionedBuildItem>)this._items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<VersionedBuildItem>)this._items).GetEnumerator();

    public int Count => this._items.Length;
}
