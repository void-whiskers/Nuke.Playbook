using Nuke.Playbook.Docker;
using Nuke.Playbook.SqlServer;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>A build that understands sql packages, with the sql server engine.</summary>
internal sealed partial class SqlServerBuild() : Wargame(WarGameType.Server), ISqlServer
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: true);
}
