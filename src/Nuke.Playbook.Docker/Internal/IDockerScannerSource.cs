using Nuke.Playbook.Docker.Scanning;

namespace Nuke.Playbook.Docker.Internal;

/// <summary>The image scanners the build has: the ones scanner plugins added to the container, which may be none.</summary>
internal interface IDockerScannerSource
{
    IReadOnlyCollection<IDockerScanner> Scanners { get; }
}
