namespace Nuke.Playbook.Docker.Meta;

public record DockerInfo
{
    public required IReadOnlyCollection<string> Tags { get; init; }
    public required IReadOnlyCollection<string> Labels { get; init; }
    public required IReadOnlyCollection<string> BuildArgs { get; init; }
    public required string Repository { get; init; }
    public string? LocalBase { get; init; }
}
