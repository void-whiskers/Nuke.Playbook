using System.Diagnostics;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Testing;
using Serilog;

namespace Nuke.Playbook.Sql.TestContainers.Internal;

internal static class DatabaseVerification
{
    // pure orchestration - every dialect implements the three DatabaseVerification operations
    // however it needs to, see IVerificationQueries
    public static async Task<DatabaseVerificationSummary> RunVerificationTestsAsync(this Database database, Stopwatch stopwatch)
    {
        var queries = database.Engine.VerificationQueries;

        var connection = database.GetConnection();
        await using var _ = connection.ConfigureAwait(false);
        foreach (var verifiedSchema in database.VerifiedSchemas)
        {
            Log.Debug("Adding Verified Schema {schema}", $"[{verifiedSchema}]");
            await queries.AddOwnedSchemaAsync(connection, verifiedSchema).ConfigureAwait(false);
        }

        foreach (var ignoredObject in database.IgnoredObjects)
        {
            Log.Debug("Ignoring Object {schema}.{name}", ignoredObject.Schema, ignoredObject.Object);
            await queries.AddIgnoredItemAsync(connection, ignoredObject.Schema, ignoredObject.Object).ConfigureAwait(false);
        }

        var results = await queries.RunVerificationTestsAsync(connection).ConfigureAwait(false);
        return BuildSummary(database, results.ToArray(), stopwatch.Elapsed);
    }

    // maps the dialect-specific stored proc result rows straight into the shared DatabaseVerificationSummary
    private static DatabaseVerificationSummary BuildSummary(Database database, IReadOnlyCollection<VerificationTestResult> results, TimeSpan duration)
    {
        var failed = results.Where(r => r.TestResult == TestResult.Failed).ToArray();

        return new DatabaseVerificationSummary
        {
            DatabaseName = database.Name,
            Outcome = failed.Length > 0 ? DatabaseVerificationOutcome.SchemaValidationFailed : DatabaseVerificationOutcome.Passed,
            TotalObjects = results.Count,
            Passed = results.Count(r => r.TestResult == TestResult.Passed),
            Failed = failed.Length,
            Skipped = results.Count(r => r.TestResult == TestResult.Skipped),
            FailedObjects = failed.Select(r => $"[{r.SchemaName}].[{r.ObjectName}]: {r.Message}").ToArray(),
            Duration = duration,
        };
    }
}
