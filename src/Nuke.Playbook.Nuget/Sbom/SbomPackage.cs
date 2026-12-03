using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Nuget.Sbom;

/// <summary>The package the software bills of materials of a release are collected into, as an artifact, so it can be promoted like any other package.</summary>
internal sealed class SbomPackage : BuildArtifact, ILibraryArtifact
{
    public override string Type { get; } = nameof(SbomPackage);
    public override string NativeName => this.Name;
    public override string NativeFullName => this.Name;
    public override string FullyQualifiedName => this.Name;
    public override string FriendlyType { get; } = "Software bills of materials";
    public override string Emoji { get; } = "📜";
}
