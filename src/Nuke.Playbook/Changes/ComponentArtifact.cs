namespace Nuke.Playbook.Changes;

public record ComponentArtifact
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Reference { get; init; }
    public required string Emoji { get; init; }
}
