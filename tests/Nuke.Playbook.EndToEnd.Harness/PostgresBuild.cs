using Nuke.Playbook.Docker;
using Nuke.Playbook.Postgres;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>A build that understands postgres databases.</summary>
internal sealed partial class PostgresBuild() : Wargame(WarGameType.Server), IPostgres
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: true);
}
