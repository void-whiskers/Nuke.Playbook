using System.Collections.Generic;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Docker.Scanning;

namespace Nuke.Playbook.Docker.Tests;

/// <summary>The scanners a test says the build has.</summary>
internal sealed class StaticScanners : IDockerScannerSource
{
    public StaticScanners(params IDockerScanner[] scanners) => this.Scanners = scanners;

    public IReadOnlyCollection<IDockerScanner> Scanners { get; }
}
