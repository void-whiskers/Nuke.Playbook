namespace Nuke.Playbook.DotNet.EntityFramework;

/// <summary>What the <c>[ef]</c> table of a meta file says, as read; <see cref="EntityFrameworkComponent"/> checks it.</summary>
internal sealed record EntityFrameworkMeta
{
    public string? DatabaseName { get; init; }

    public string? ContextFolder { get; init; }

    public string? ContextName { get; init; }

    public string? ModelsFolder { get; init; }

    public string? ModelsNamespace { get; init; }

    public required IReadOnlyCollection<string> Schemas { get; init; }

    public string? ContextNamespace { get; init; }

    public bool Plural { get; init; }
}
