using Tommy;

namespace Nuke.Playbook.Meta;

public record ParsedMetaFile : MetaFile
{
    public required TomlTable Data { get; init; }
    public required string Name { get; init; }
}
