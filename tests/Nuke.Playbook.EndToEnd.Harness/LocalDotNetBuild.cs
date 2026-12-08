using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>The same build, run on a developer's machine.</summary>
internal sealed partial class LocalDotNetBuild() : Wargame(WarGameType.Local), IDotNet
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: false);
}
