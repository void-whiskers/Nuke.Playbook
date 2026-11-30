using Nuke.Common.IO;

namespace Nuke.Playbook.Changes;

public record ChangeSummary
{
    public required IReadOnlySet<AbsolutePath> ChangedBuildFiles { get; init; }
    public required IReadOnlySet<string> ReferencedIssues { get; init; }

    /// <summary>Every component is versioned, whatever changed: the pull request, or one the build merged, has the `version:all` label.</summary>
    public bool VersionEverything { get; init; }
}
