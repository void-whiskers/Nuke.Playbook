using System.Collections.Concurrent;

namespace Nuke.Playbook.File.Embedded;

public static class EmbeddedResources
{
    private static ConcurrentDictionary<Type, EmbeddedResource> _resources = new();

    public static string GetResource<T>(string name)
        where T : IEmbeddedResourceMarker
    {
        var resource = _resources.GetOrAdd(typeof(T), s => new EmbeddedResource(s));

        return resource.GetResource(name);
    }

    public static Stream GetResourceStream<T>(string name)
        where T : IEmbeddedResourceMarker
    {
        var resource = _resources.GetOrAdd(typeof(T), s => new EmbeddedResource(s));

        return resource.GetResourceStream(name);
    }

    /// <summary>Names (usable with <see cref="GetResource{T}"/>) of every embedded resource next to <typeparamref name="T"/>.</summary>
    public static IReadOnlyList<string> AllFiles<T>()
        where T : IEmbeddedResourceMarker
    {
        var resource = _resources.GetOrAdd(typeof(T), s => new EmbeddedResource(s));

        return resource.AllFiles();
    }
}
