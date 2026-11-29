using JetBrains.Annotations;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Component;

[PublicAPI]
public interface IBuildItemsCollection : IReadOnlyCollection<VersionedBuildItem>
{
    IBuildItemsCollection OnlyChanged();
    IReadOnlyCollection<VersionedBuildItem<T>> WithAction<T>() where T : class, IBuildAction;

    IReadOnlyCollection<VersionedBuildItem> ContainsAction<T>() where T : class, IBuildAction;
}
