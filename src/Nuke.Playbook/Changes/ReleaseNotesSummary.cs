namespace Nuke.Playbook.Changes;

public record ReleaseNotesSummary
{
    public required IReadOnlyCollection<ComponentVersion> Components { get; init; }
    public required IReadOnlyCollection<ReleaseNote> Notes { get; init; }
}
