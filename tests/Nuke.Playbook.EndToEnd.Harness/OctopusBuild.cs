using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.Octopus;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>A build with the dotnet plugin and the octopus deployment plugin.</summary>
internal sealed partial class OctopusBuild() : Wargame(WarGameType.Server), IDotNet, IOctopusDeployment
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: true);
}
