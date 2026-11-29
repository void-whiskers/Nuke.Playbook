using System.Data;
using System.Data.Common;
using Dapper;
using Nuke.Playbook.Sql.Engine;

namespace Nuke.Playbook.SqlServer.Engine;

internal sealed class SqlServerVerificationQueries : IVerificationQueries
{
    public Task AddOwnedSchemaAsync(DbConnection connection, string schemaName) =>
        connection.ExecuteAsync("[DatabaseVerification].[AddOwnedSchema]", new { schemaName }, commandType: CommandType.StoredProcedure);

    public Task AddIgnoredItemAsync(DbConnection connection, string schemaName, string objectName) =>
        connection.ExecuteAsync("[DatabaseVerification].[AddIgnoredItem]", new { schemaName, objectName }, commandType: CommandType.StoredProcedure);

    public async Task<IEnumerable<VerificationTestResult>> RunVerificationTestsAsync(DbConnection connection) =>
        await connection.QueryAsync<VerificationTestResult>("[DatabaseVerification].[RunVerificationTests]", commandType: CommandType.StoredProcedure).ConfigureAwait(false);
}
