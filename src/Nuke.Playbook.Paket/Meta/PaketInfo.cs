namespace Nuke.Playbook.Paket.Meta;

public record PaketInfo
{
    public string? Description { get; init; }
    public required IReadOnlyCollection<string> Files { get; init; }
    public required IReadOnlyCollection<string> Options { get; init; }
    public required IReadOnlyCollection<string> Dependencies { get; init; }
    public string? Author { get; init; }
}
