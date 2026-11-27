namespace Nuke.Playbook.Meta;

public record FailedMetaFile : MetaFile
{
    public required string Message { get; init; }
}
