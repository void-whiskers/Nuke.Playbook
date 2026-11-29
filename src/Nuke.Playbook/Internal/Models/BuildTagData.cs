using Nuke.Playbook.Deployment;

namespace Nuke.Playbook.Internal.Models;

public class BuildTagData
{
    public IReadOnlyCollection<BuildItemVersionData> Components { get; init; } = Array.Empty<BuildItemVersionData>();
    public IReadOnlyCollection<OctopusReleaseSummary>? Releases { get; init; }
}
