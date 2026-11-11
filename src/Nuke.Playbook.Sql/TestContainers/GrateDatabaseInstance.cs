using Nuke.Playbook.Sql.Action;

namespace Nuke.Playbook.Sql.TestContainers;

internal class GrateDatabaseInstance
{
    public required GrateDatabaseVerification Database { get; init; }

    public required Database Instance { get; init; }
}
