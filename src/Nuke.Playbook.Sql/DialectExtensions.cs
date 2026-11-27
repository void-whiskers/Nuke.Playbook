namespace Nuke.Playbook.Sql;

internal static class DialectExtensions
{
    // the exact value Grate's --databasetype expects (see src/Grate.Base/.deploy/GrateEntrypoint.sh)
    public static string ToGrateDatabaseType(this Dialect dialect) => dialect switch
    {
        Dialect.MsSql => "sqlserver",
        Dialect.Postgres => "postgresql",
        _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, "Unknown dialect"),
    };
}
