namespace Nuke.Playbook.DotNet.Meta;

/// <summary>The <c>[coverage]</c> table of a test project's meta file.</summary>
internal sealed record CoverageMeta
{
    public required IReadOnlyCollection<string> Includes { get; init; }

    public required IReadOnlyCollection<string> Excludes { get; init; }
}
