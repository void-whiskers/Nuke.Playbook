using Nuke.Common.IO;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.DotNet.Action;

public class DotnetPack : BuildArtifact, ILibraryArtifact
{
    public required AbsolutePath ProjectFile { get; init; }
    public override string Type { get; } = nameof(DotnetPack);
    public override string NativeName => this.Name;
    public override string NativeFullName => this.Name;
    public override string FullyQualifiedName => this.Name;
    public override string FriendlyType { get; } = "Nuget Package";
    public override string Emoji { get; } = "📦";
    public override bool HasProjectSbom => true;
}
