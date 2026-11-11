using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using SimpleInjector;

namespace Nuke.Playbook.Component;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class BuildComponentRegistry : IBuildComponentRegistry
{
    private readonly Container _container;

    public BuildComponentRegistry(Container container)
    {
        this._container = container;
    }

    // components are only ever registered under the IBuildComponent collection (plugins call
    // container.Collection.Append<IBuildComponent, X>()) - querying by a more specific marker
    // interface (IVersionActions, IValidateActions, ...) filters in memory here, matching the
    // OfType<T>() semantics of the static BuildComponents.Components<T>() this replaces, rather than
    // requiring every plugin to additionally register each component under every marker interface
    // it happens to implement.
    public IReadOnlyCollection<T> Components<T>() where T : class, IBuildComponent =>
        this._container.GetAllInstances<IBuildComponent>().OfType<T>().ToImmutableArray();
}
