using JetBrains.Annotations;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Sql.Action;

namespace Nuke.Playbook.Sql;

[PublicAPI]
internal static class SqlExtensions
{

    public static IReadOnlyCollection<VersionedBuildItem<GrateDatabaseVerification>> ChangedDatabases(this IBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.BuildItems.OnlyChanged().WithAction<GrateDatabaseVerification>();
    }
}
