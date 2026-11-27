using System.Collections.Concurrent;
using System.Reflection;

namespace Nuke.Playbook.File.Embedded;

internal class EmbeddedResource
{
    private readonly Assembly _assembly;
    private readonly string _baseNamespace;
    private ConcurrentDictionary<string, string> _resources = new(StringComparer.Ordinal);

    public EmbeddedResource(Type marker)
    {
        this._assembly = marker.Assembly;
        this._baseNamespace = marker.Namespace ?? string.Empty;
    }

    public string GetResource(string name)
    {
        return this._resources.GetOrAdd(
            name,
            s =>
            {
                using var stream = this.GetResourceStream(name);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
        );
    }

    public Stream GetResourceStream(string name)
    {
        var resourceName = $"{this._baseNamespace}.{name}";
        var stream = this._assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
            throw new InvalidOperationException(
                $"Resource cannot be located: '{resourceName}'"
            );
        return stream;
    }

    public IReadOnlyList<string> AllFiles()
    {
        var prefix = $"{this._baseNamespace}.";
        return this._assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(name => name[prefix.Length..])
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }
}
