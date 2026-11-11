namespace Nuke.Playbook.Meta;

public record PackageInfo<T> where T : struct
{
    public required T? Type { get; init; }
    public required string? Contents { get; init; }
}
