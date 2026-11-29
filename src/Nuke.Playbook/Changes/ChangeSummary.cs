using Nuke.Common.IO;

namespace Nuke.Playbook.Changes;

public record ChangeSummary
{
    public required IReadOnlySet<AbsolutePath> ChangedBuildFiles { get; init; }
    public required IReadOnlySet<string> ReferencedIssues { get; init; }
}
