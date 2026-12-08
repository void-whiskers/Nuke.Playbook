using Nuke.Playbook.Deployment;
using Nuke.Playbook.Scanning;

namespace Nuke.Playbook.Internal.Models;

public class BuildTagData
{
    public IReadOnlyCollection<BuildItemVersionData> Components { get; init; } = Array.Empty<BuildItemVersionData>();
    public IReadOnlyCollection<OctopusReleaseSummary>? Releases { get; init; }

    /// <summary>What the image scans of the release candidate found, so the versioning pull request can show it. Null when nothing was scanned.</summary>
    public IReadOnlyCollection<ImageScanSummary>? ImageScans { get; init; }

    /// <summary>The version the release candidate gave the SBOM package, so the release knows which one to promote. Null when there is none.</summary>
    public string? SbomPackageVersion { get; init; }
}
