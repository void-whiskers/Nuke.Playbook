using Nuke.Playbook.Context;
using SimpleInjector;

namespace Nuke.Playbook.Extension;

/// <summary>
/// One plugin's registration, as generated onto the build definition: the plugin interface (the T in
/// <see cref="IPlaybookPlugin{TSelf}"/>, so it can be logged or inspected) and its <c>Register</c> method.
/// Kept as an ordered list rather than a dictionary because the order is the point - a plugin always
/// registers after the plugin interfaces it inherits.
/// </summary>
public sealed record PluginRegistration(Type Plugin, Action<Container, IPluginContext> Register);
