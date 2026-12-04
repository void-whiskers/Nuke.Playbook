using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Grype;
using Nuke.Playbook.DotNet;

namespace Nuke.Playbook.EndToEnd.Tests;

/// <summary>A build with the dotnet plugin and the Grype scanner.</summary>
internal sealed partial class GrypeBuild() : Wargame(WarGameType.Server), IDotNet, IGrypeScanning
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: true);
}
