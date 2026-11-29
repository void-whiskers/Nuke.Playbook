namespace Nuke.Playbook.Octopus.Internal;

internal sealed class OctopusProjectArtifacts
{
    public required string ProjectName { get; init; }
    public required string Space { get; init; }
    public required IReadOnlyCollection<OctopusProjectArtifact> Artifacts { get; init; }
}
