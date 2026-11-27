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
    bool TryGetDatabaseByName(string name, [NotNullWhen(true)] out IVerifiedDatabase? database);
}
