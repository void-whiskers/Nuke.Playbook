using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Docker.Scanning;
using SimpleInjector;

namespace Nuke.Playbook.Docker.Internal;

/// <summary>
/// Reads the scanners from the container when they are asked for, after every plugin has registered. The container is not given a collection of its own to start with:
/// registering an empty one would replace (the container allows overriding) the scanners of a plugin that does not inherit <see cref="IDocker"/> and registers first.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DockerScannerSource : IDockerScannerSource
{
    private readonly Container _container;

    public DockerScannerSource(Container container)
    {
        this._container = container;
    }

    public IReadOnlyCollection<IDockerScanner> Scanners =>
        this._container.GetRegistration<IEnumerable<IDockerScanner>>(throwOnFailure: false)?.GetInstance() is IEnumerable<IDockerScanner> scanners
            ? scanners.ToArray()
            : [];
}
