using System.Collections;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Component;

internal class NullBuildItemsCollection : IBuildItemsCollection
{
    private NullBuildItemsCollection()
    {
    }

    public static IBuildItemsCollection Instance { get; } = new NullBuildItemsCollection();
    public IEnumerator<VersionedBuildItem> GetEnumerator() => ThrowNotInitialised<IEnumerator<VersionedBuildItem>>();

    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

    public IBuildItemsCollection OnlyChanged() => ThrowNotInitialised<IBuildItemsCollection>();

    public IReadOnlyCollection<VersionedBuildItem<T>> WithAction<T>() where T : class, IBuildAction => ThrowNotInitialised<IReadOnlyCollection<VersionedBuildItem<T>>>();
    public IReadOnlyCollection<VersionedBuildItem> ContainsAction<T>() where T : class, IBuildAction => ThrowNotInitialised<IReadOnlyCollection<VersionedBuildItem>>();

    public int Count => ThrowNotInitialised<int>();

    private static T ThrowNotInitialised<T>() => throw new InvalidOperationException("Build Items have not been populated yet.");
}
