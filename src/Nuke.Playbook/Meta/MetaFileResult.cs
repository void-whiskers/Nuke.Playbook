namespace Nuke.Playbook.Meta;

internal record MetaFileResult
{
    public required IReadOnlyCollection<ParsedMetaFile> ParsedFiles { get; init; }
    public required IReadOnlyCollection<FailedMetaFile> FailedFiles { get; init; }
}
