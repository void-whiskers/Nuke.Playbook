using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Tests.Internal;

// IBase.Container/PluginContext/TargetGraphState are static fields shared process-wide by design
// - IBase.Initialise() overwrites them directly, with no
// locking, so any two tests that both touch IBase concurrently can race and corrupt each other's
// container. xUnit only runs the [Fact]s within one class sequentially; different classes run in
// parallel unless told otherwise. IBaseStaticState is the shared [Collection] every test touching
// IBase.Initialise() must carry, so they all serialize against each other.
[CollectionDefinition(Name)]
[SuppressMessage("Performance", "CA1812", Justification = "xUnit collection-definition marker class - discovered by attribute, never instantiated directly, and xUnit1027 requires it public")]
[SuppressMessage("Performance", "CA1515", Justification = "xUnit collection-definition marker class - discovered by attribute, never instantiated directly, and xUnit1027 requires it public")]
public sealed class IBaseStaticState
{
    public const string Name = "IBase static state";
}
