using Nuke.Playbook.Docker;
using Nuke.Playbook.Sql;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>A build with the sql plugin but no engine for any dialect.</summary>
internal sealed partial class SqlWithoutEngineBuild() : Wargame(WarGameType.Server), ISql
{
    bool IDocker.DockerAvailable => FakeDocker.IsAvailable(serverBuild: true);
}
