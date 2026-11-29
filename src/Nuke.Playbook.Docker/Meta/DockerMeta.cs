namespace Nuke.Playbook.Docker.Meta;

/// <summary>The <c>[docker]</c> table of a meta file, and the dockerfiles beside it.</summary>
public sealed record DockerMeta
{
    public required DockerInfo Info { get; init; }

    public required IReadOnlyCollection<DockerFileInfo> Files { get; init; }
}
