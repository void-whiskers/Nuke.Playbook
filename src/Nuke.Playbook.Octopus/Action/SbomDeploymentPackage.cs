using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Octopus.Action;

/// <summary>The package of every software bill of materials, as a deployment package of one Octopus space: it is promoted from, and pushed to, that space's built-in feed.</summary>
public sealed class SbomDeploymentPackage : BuildArtifact, IDeploymentArtifact
{
    public required string Space { get; init; }
    public override string Type => nameof(SbomDeploymentPackage);
    public override string NativeName => this.Name;
    public override string NativeFullName => this.Name;
    public override string FullyQualifiedName => this.Name;
    public override string FriendlyType { get; } = "Software bills of materials";
    public override string Emoji { get; } = "📜";
}
