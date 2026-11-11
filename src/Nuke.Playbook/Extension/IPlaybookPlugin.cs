using Nuke.Playbook.Context;
using SimpleInjector;

namespace Nuke.Playbook.Extension;

/// <summary>
/// Implemented by a plugin's interface (<c>interface INuget : IPackage, IPlaybookPlugin&lt;INuget&gt;</c>)
/// to register its services into the DI container. The Nuke.Playbook.Generators source generator
/// finds every one a build definition picks up and wires its <see cref="Register"/> into
/// Playbook.PluginRegistrations, ordered so a plugin always registers after any plugin interface it
/// inherits - so the build definition has to be <c>partial</c>.
///
/// Closed over the plugin's own interface rather than shared as a plain interface: two plugin
/// interfaces overriding one shared default method can't both sit on the same build (CS8705), but
/// IPlaybookPlugin&lt;INuget&gt; and IPlaybookPlugin&lt;IDotNet&gt; are different interfaces, each with its own slot.
/// Implement it explicitly as a default method on the plugin interface, so the plugin's
/// [Parameter]s are in scope as <c>this</c>.
///
/// Runs inside IBase.CoreBoot once the core registrations are in place, before the container is
/// verified - register only, never resolve (that locks the container), and registering the same type
/// as a core registration overrides it.
/// </summary>
public interface IPlaybookPlugin<TSelf>
    where TSelf : IPlaybookPlugin<TSelf>
{
    void Register(Container container, IPluginContext pluginContext);
}
