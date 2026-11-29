using Nuke.Common;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Sql.Action;

namespace Nuke.Playbook.Sql;

public static class SqlTargetExtensions
{
    public static ITargetDefinition OnlyWhenVerificationEnabled(this ITargetDefinition targetDefinition, ISql sql)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenDynamic(() => !sql.NoVerify, "verification is not switched off (--noVerify)");
    }

    public static ITargetDefinition OnlyWhenSqlDatabasesToTest(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<GrateDatabaseVerification>(c => c.ChangedDatabases(), $"has one or more {nameof(GrateDatabaseVerification)} that are versioned with schema validation enabled");
    }
}
