using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Changes;

public record ReleaseNote
{
    public required string IssueId { get; init; }
    public required string IssueTitle { get; init; }

    [SuppressMessage("Design", "CA1056", Justification = "Rendered into markdown as text and read from the GitHub API as a string, never navigated as a Uri")]
    public required string IssueUrl { get; init; }

    public required string Notes { get; init; }
}
