namespace Nuke.Playbook.Sql;

/// <summary>What the <c>[sql]</c> table of a meta file says, as read; <see cref="SqlComponent"/> checks it.</summary>
internal sealed record SqlMeta
{
    public Dialect? Dialect { get; init; }

    public required string VerificationDockerTag { get; init; }

    public required IReadOnlyCollection<string> Schemas { get; init; }

    public required IReadOnlyCollection<string> Ignored { get; init; }
}
