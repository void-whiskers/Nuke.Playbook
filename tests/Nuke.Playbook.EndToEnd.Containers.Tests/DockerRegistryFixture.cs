using System;
using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

/// <summary>
/// One throwaway docker registry for all the tests of a class, started the first time a test asks for it (so not before
/// the test has checked that docker is there) and removed when the class is done. Tests call <see cref="Reset"/> first, so
/// each starts with an empty registry.
/// </summary>
[SuppressMessage("Performance", "CA1515", Justification = "xUnit class fixtures must be public")]
public sealed class DockerRegistryFixture : IDisposable
{
    private readonly Lazy<LocalDockerRegistry> _registry = new(LocalDockerRegistry.Start);

    /// <summary>The registry's address, e.g. <c>127.0.0.1:49153</c>.</summary>
    internal string Host => this._registry.Value.Host;

    public void Dispose()
    {
        if (this._registry.IsValueCreated)
        {
            this._registry.Value.Dispose();
        }
    }

    /// <summary>Empties the registry and removes the images built against it - call at the start of every test.</summary>
    internal void Reset() => this._registry.Value.Reset();
}
