using SimpleInjector;

namespace Nuke.Playbook.Internal;

public static class ContainerExtensions
{
    public static T Resolve<T>(this Container container) where T : class
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.GetInstance<T>();
    }
}
