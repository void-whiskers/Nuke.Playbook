using Nuke.Playbook.Component.Actions;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Octopus.Internal;

internal sealed class OctopusProjectArtifact
{
    public required Version Version { get; init; }
    public required IDeploymentArtifact Artifact { get; init; }
}
