using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Octopus.Action;



public class DeploymentPackage : BuildArtifact, IDeploymentArtifact
{
    public required string Space { get; init; }
    public override string Type => nameof(DeploymentPackage);

    public override string NativeName => $"{this.Name}.Deployment";
    public override string NativeFullName => this.NativeName;
    public override string FullyQualifiedName => this.NativeName;

    public override string FriendlyType { get; } = "Octopus Deployment Package";
    public override string Emoji { get; } = "🐙";
    public override bool HasProjectSbom => true;
}
