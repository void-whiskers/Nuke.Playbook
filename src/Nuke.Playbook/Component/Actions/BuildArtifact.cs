namespace Nuke.Playbook.Component.Actions;

public abstract class BuildArtifact : BuildAction, IBuildArtifact
{
    public abstract string FriendlyType { get; }
    public abstract string Emoji { get; }
    public required string Name { get; init; }
    public abstract string NativeName { get; }
    public abstract string NativeFullName { get; }
    public abstract string FullyQualifiedName { get; }
    public virtual bool HasProjectSbom => false;
}
