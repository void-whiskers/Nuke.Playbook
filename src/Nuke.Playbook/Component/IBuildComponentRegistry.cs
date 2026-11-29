namespace Nuke.Playbook.Component;

/// <summary>
/// Replaces the static Nuke.Playbook.Component.BuildComponents registry. Plugins append their
/// IBuildComponent implementations into the DI container's collection registrations during
/// ConfigureServices; consumers resolve this instead of calling BuildComponents.Components&lt;T&gt;().
///
/// </summary>
public interface IBuildComponentRegistry
{
    IReadOnlyCollection<T> Components<T>() where T : class, IBuildComponent;
}
