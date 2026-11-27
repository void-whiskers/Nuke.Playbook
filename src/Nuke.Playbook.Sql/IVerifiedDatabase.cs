namespace Nuke.Playbook.Sql;

/// <summary>
/// A database the deployment verification has migrated, as other plugins (EntityFramework scaffolds its context from it) see it:
/// where to connect, which entity framework provider package matches its dialect, and what schemas it ended up with. Keeps them
/// from reaching into the test container machinery behind it.
/// </summary>
public interface IVerifiedDatabase
{
    string ConnectionString { get; }

    string EfProviderPackageName { get; }

    Task<IReadOnlyCollection<string>> GetSchemasAsync();
}
