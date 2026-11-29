namespace Nuke.Playbook.Octopus;

/// <summary>What the <c>[octopus]</c> table of a meta file says, as read; <see cref="OctopusComponent"/> checks it.</summary>
internal sealed record OctopusMeta
{
    public required IReadOnlyCollection<string> ProjectNames { get; init; }

    public required string Space { get; init; }
}
