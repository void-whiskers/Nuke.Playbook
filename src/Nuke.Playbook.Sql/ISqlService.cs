using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Sql;

/// <summary>
/// The one service interface for this component library - SqlDeploymentVerification's target body
/// calls RunDeploymentVerificationAsync directly; TryGetDatabaseByName is the one member other
/// component libraries (EntityFramework) reach across into. Owns the running test-server/database
/// lifecycle itself (previously ISqlTestEnvironment) - no intermediate object between this and the
/// Testcontainers/grate calls it makes.
/// </summary>
public interface ISqlService
{
    Task RunDeploymentVerificationAsync();

    /// <summary>Starts the named databases (by their image name) that have not been verified yet, whether or not they changed. Used when something else needs a database to be running.</summary>
    Task EnsureDatabasesAsync(IReadOnlyCollection<string> names);

    bool TryGetDatabaseByName(string name, [NotNullWhen(true)] out IVerifiedDatabase? database);
}
