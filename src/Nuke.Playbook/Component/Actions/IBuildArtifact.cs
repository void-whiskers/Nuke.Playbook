namespace Nuke.Playbook.Component.Actions;

public interface IBuildArtifact : IBuildAction
{
    public string FriendlyType { get; }
    public string Emoji { get; }
    public string Name { get; }
    public string NativeName { get; }
    public string NativeFullName { get; }
    public string FullyQualifiedName { get; }

    /// <summary>
    /// Whether a software bill of materials is made from the .NET project this artifact is made from (its resolved dependencies), when the
    /// build definition asks for them. It is described as an application when the artifact is an <see cref="IDeploymentArtifact"/>, otherwise as a library.
    /// </summary>
    bool HasProjectSbom { get; }
}
