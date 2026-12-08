using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.Octopus;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>The same build, run on a developer's machine.</summary>
internal sealed partial class LocalOctopusBuild() : Wargame(WarGameType.Local), IDotNet, IOctopusDeployment
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: false);
}
