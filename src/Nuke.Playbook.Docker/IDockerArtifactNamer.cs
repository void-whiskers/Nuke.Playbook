namespace Nuke.Playbook.Docker;

/// <summary>
/// Computes the identity (native/full/qualified names, org) a DockerImage needs, given the raw
/// artifact name. Registered unconditionally by IDocker's Register and constructor-injected into
/// whichever IBuildComponent builds a DockerImage (DockerComponent, DotnetComponent, SqlComponent),
/// so those components do the naming up front and DockerImage itself stays plain data - a test can
/// construct one with literal strings and no DI container at all. The implementation reads
/// IDockerSettingsProvider, so calling NameFor still throws the "not configured" signal if Docker
/// registry/org were never set, but only when a component actually builds an image - never merely
/// from being constructed.
/// </summary>
public interface IDockerArtifactNamer
{
    DockerArtifactName NameFor(string name);
}
