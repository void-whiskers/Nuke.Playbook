using System.Data.Common;

namespace Nuke.Playbook.Sql.Engine;

// the three DatabaseVerification operations, one method each - every dialect implements them
// however it needs to (stored procedure, function, CALL vs SELECT, whatever), so nothing about
// the calling convention leaks into the shared orchestration in TestContainers.Internal.DatabaseVerification
public interface IVerificationQueries
{
    Task AddOwnedSchemaAsync(DbConnection connection, string schemaName);
    Task AddIgnoredItemAsync(DbConnection connection, string schemaName, string objectName);
    Task<IEnumerable<VerificationTestResult>> RunVerificationTestsAsync(DbConnection connection);
}
