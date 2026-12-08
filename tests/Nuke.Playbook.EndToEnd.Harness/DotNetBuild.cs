using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>The smallest build with a real plugin: Playbook plus the dotnet plugin.</summary>
internal sealed partial class DotNetBuild() : Wargame(WarGameType.Server), IDotNet
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: true);
}
