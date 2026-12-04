using Nuke.Common.IO;

namespace Nuke.Playbook.Docker.Grype.Cli;

/// <summary>Thin wrapper over the real Grype, run from its official image. No decisions are made here.</summary>
public interface IGrypeCli
{
    /// <summary>Scans a saved image and returns Grype's JSON report of it.</summary>
    string Scan(AbsolutePath archive);
}
