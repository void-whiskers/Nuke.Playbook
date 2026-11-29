using System.Data.Common;
using Dapper;
using Nuke.Playbook.Sql.Engine;

namespace Nuke.Playbook.Postgres.Engine;

// everything here is invoked as a plain SELECT (CommandType.Text, Dapper's default) rather than
// CommandType.StoredProcedure/CALL - Npgsql's CALL-based stored-procedure parameter derivation
// proved unreliable in practice (kept reporting "procedure ... does not exist" against objects that
// demonstrably existed with matching signatures), so all three routines are plain SQL FUNCTIONs
internal sealed class PostgresVerificationQueries : IVerificationQueries
{
    public Task AddOwnedSchemaAsync(DbConnection connection, string schemaName) =>
        connection.ExecuteAsync("SELECT \"DatabaseVerification\".\"AddOwnedSchema\"(@schemaName)", new { schemaName });

    public Task AddIgnoredItemAsync(DbConnection connection, string schemaName, string objectName) =>
        connection.ExecuteAsync("SELECT \"DatabaseVerification\".\"AddIgnoredItem\"(@schemaName, @objectName)", new { schemaName, objectName });

    public async Task<IEnumerable<VerificationTestResult>> RunVerificationTestsAsync(DbConnection connection) =>
        await connection.QueryAsync<VerificationTestResult>("SELECT * FROM \"DatabaseVerification\".\"RunVerificationTests\"()").ConfigureAwait(false);
}
