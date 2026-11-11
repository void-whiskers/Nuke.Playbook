using System.Collections.Frozen;
using System.Collections.Immutable;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Component;

public class BuildActionValidationContext
{
    private readonly FrozenDictionary<BuildItem, BuildActionsContext> _items;

    public BuildActionValidationContext(IReadOnlyCollection<BuildActionsContext> contexts)
    {
        this._items = contexts.ToFrozenDictionary(x => x.Item);
    }

    public ImmutableArray<BuildItem> Items => this._items.Keys;


    public IReadOnlyCollection<BuildActionsContextAndAction<T>> GetAllActions<T>() where T : BuildAction
    {
        return this._items.Where(kvp => kvp.Key.Actions.OfType<T>().Any()).SelectMany(kvp => kvp.Key.Actions.OfType<T>().Select(a => new BuildActionsContextAndAction<T> { Context = kvp.Value, Action = a })).ToArray();
    }

    public IReadOnlyCollection<BuildActionsContextAndAction<T>> GetAllActions<T>(Func<T, bool> predicate) where T : BuildAction
    {
        return this._items.Where(kvp => kvp.Key.Actions.OfType<T>().Any()).SelectMany(kvp => kvp.Key.Actions.OfType<T>().Where(predicate).Select(a => new BuildActionsContextAndAction<T> { Context = kvp.Value, Action = a })).ToArray();
    }
}
