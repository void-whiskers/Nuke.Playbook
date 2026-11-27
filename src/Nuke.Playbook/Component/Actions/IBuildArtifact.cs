namespace Nuke.Playbook.Component.Actions;

public interface IBuildArtifact : IBuildAction
{
    public string FriendlyType { get; }
    public string Emoji { get; }
    public string Name { get; }
    public string NativeName { get; }
    public string NativeFullName { get; }
    public string FullyQualifiedName { get; }
}
