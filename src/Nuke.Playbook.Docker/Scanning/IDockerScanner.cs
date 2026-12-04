namespace Nuke.Playbook.Docker.Scanning;

/// <summary>
/// Looks for vulnerabilities in the images a build makes. A scanner is a plugin of its own, so a build only has one when it asks for it, and the Docker plugin
/// does not depend on any of them. Every scanner a build has is run on every image it changed.
/// </summary>
public interface IDockerScanner
{
    /// <summary>The name of the scanner, as the build's output and its failure message give it.</summary>
    string Name { get; }

    /// <summary>Scans one image. A scanner that cannot do it throws, which fails the build.</summary>
    ScanResult Scan(ImageToScan image);
}
