namespace Nuke.Playbook.Octopus;

/// <summary>Whether a <c>[package]</c> table asks for a deployment package for Octopus, and the extra files it should hold.</summary>
internal sealed record DeploymentPackageMeta
{
    public required bool Wanted { get; init; }

    public required IReadOnlyCollection<string> Files { get; init; }
}
