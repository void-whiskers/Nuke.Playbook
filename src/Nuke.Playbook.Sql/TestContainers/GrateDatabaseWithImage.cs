using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Sql.Action;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Sql.TestContainers;

internal class GrateDatabaseWithImage
{
    public required Version Version { get; init; }
    public required GrateDatabaseVerification Database { get; init; }
    public required DockerImage Image { get; init; }
};
