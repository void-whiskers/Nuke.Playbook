using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Abstractions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Microsoft.Extensions.Logging.Abstractions;
using Nuke.Common.Utilities;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Sql.Action;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.Models;
using Nuke.Playbook.Sql.TestContainers;
using Nuke.Playbook.Sql.TestContainers.Exceptions;
using Nuke.Playbook.Testing;
using Serilog;

namespace Nuke.Playbook.Sql.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class SqlService : ISqlService
{
    private readonly IBuildContextMutator _buildContext;
    private readonly Dictionary<string, GrateDatabaseInstance> _databaseInstances = new(StringComparer.Ordinal);
    private readonly ISqlEngineRegistry _engineRegistry;
    private readonly IFileSystem _fileSystem;
    private readonly ILocalBaseImageResolver _localBaseImageResolver;
    private readonly Lazy<INetwork> _network;
    private readonly Dictionary<Dialect, ISqlTestServer> _servers = new();
    private readonly List<DatabaseVerificationSummary> _summaries = [];
    private readonly Dictionary<Dialect, List<SqlDatabaseConnection>> _connections = [];

    public SqlService(IBuildContextMutator buildContext, ISqlEngineRegistry engineRegistry, ILocalBaseImageResolver localBaseImageResolver, IFileSystem fileSystem)
    {
        this._buildContext = buildContext;
        this._engineRegistry = engineRegistry;
        this._localBaseImageResolver = localBaseImageResolver;
        this._fileSystem = fileSystem;
        this._network = new Lazy<INetwork>(() => new NetworkBuilder()
            .WithName(Guid.NewGuid().ToString("D"))
            .WithCleanUp(true)
            .WithLogger(NullLogger.Instance)
            .Build());
    }

    public async Task RunDeploymentVerificationAsync() =>
        await this.VerifyAsync(DatabasesWithImages(this._buildContext.BuildItems.OnlyChanged())).ConfigureAwait(false);

    // A database is verified when it has changed. One that has not is still brought up when something else needs it running: an EF context that has to be
    // regenerated is scaffolded from its database, whether or not the database changed. What is in the repository is then what is in production, so the
    // production image is all it needs; a database that has changed is verified in full, as it would have been by the verification target.
    public async Task EnsureDatabasesAsync(IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        var needed = DatabasesWithImages(this._buildContext.BuildItems)
            .Where(d => names.Contains(d.Image.Name, StringComparer.Ordinal) && !this._databaseInstances.ContainsKey(d.Image.Name))
            .ToArray();
        var changed = DatabasesWithImages(this._buildContext.BuildItems.OnlyChanged()).Select(d => d.Image.Name).ToHashSet(StringComparer.Ordinal);

        var toVerify = needed.Where(d => changed.Contains(d.Image.Name)).ToArray();
        if (toVerify.Length > 0)
        {
            await this.VerifyAsync(toVerify).ConfigureAwait(false);
        }

        foreach (var unchanged in needed.Where(d => !changed.Contains(d.Image.Name)))
        {
            await this.StartFromProductionImageAsync(unchanged).ConfigureAwait(false);
        }
    }

    private async Task StartFromProductionImageAsync(GrateDatabaseWithImage database)
    {
        Log.Information("{database} has not changed: starting it from its production image", database.Image.Name);
        await this.EnsureServerAsync(database.Database.Dialect).ConfigureAwait(false);
        var db = this.CreateDatabaseImage(database);
        await db.StartFromProductionImageAsync().ConfigureAwait(false);

        using var connection = db.GetConnection();
        this.RecordConnections(database.Database.Dialect, [new SqlDatabaseConnection(database.Image.Name, connection.ConnectionString)]);
    }

    // the file lists every database of the dialect that has been started, not just those of one call
    [SuppressMessage("Globalization", "CA1308", Justification = "The dialect name becomes a lower-case directory name")]
    private void RecordConnections(Dialect dialect, IEnumerable<SqlDatabaseConnection> started)
    {
        var known = this._connections.GetValueOrDefault(dialect) ?? [];
        known.AddRange(started);
        this._connections[dialect] = known;
        var path = this._buildContext.TempDir / dialect.ToString().ToLower(CultureInfo.InvariantCulture) / "known-sql-instances.json";
        path.WriteJson(known);
    }

    private static IEnumerable<GrateDatabaseWithImage> DatabasesWithImages(IBuildItemsCollection items) =>
        items
            .ContainsAction<GrateDatabaseVerification>()
            .SelectMany(v => v.ExtractActions<GrateDatabaseVerification>().Select(d => new { Item = v, Database = d }))
            .SelectMany(v => v.Item.ExtractActions<DockerImage>(), (i, image) => new GrateDatabaseWithImage { Version = i.Item.Version.VersionAtBuildTime, Database = i.Database, Image = image });

    private async Task VerifyAsync(IEnumerable<GrateDatabaseWithImage> toVerify)
    {
        var databases = toVerify.GroupBy(d => d.Database.Dialect).ToArray();

        var stopwatch = new Stopwatch();
        // loop over the databases we have in the build
        foreach (var dialectDatabases in databases)
        {
            var results = new List<SqlDatabaseConnection>();
            this._summaries.AddRange(await this.VerifyDialectAsync(dialectDatabases.Key, dialectDatabases, stopwatch, results).ConfigureAwait(false));

            this.RecordConnections(dialectDatabases.Key, results);
        }

        // gather whatever verification summaries got written (pass, schema validation
        // failure or migration failure all write one - see DatabaseVerification.WriteSummary)
        // regardless of whether the loop above completed cleanly or threw partway through
        this._buildContext.SetDatabaseVerificationSummaries(this._summaries);

        if (this._summaries.Any(s => s.Outcome != DatabaseVerificationOutcome.Passed))
        {
            LogFailures(this._summaries);
            throw new VerificationFailedException("One or more databases failed schema testing");
        }
    }


    public bool TryGetDatabaseByName(string name, [NotNullWhen(true)] out IVerifiedDatabase? database)
    {
        if (this._databaseInstances.TryGetValue(name, out var instance))
        {
            database = new VerifiedDatabase(instance, this._engineRegistry.GetEngine(instance.Database.Dialect));
            return true;
        }

        database = null;
        return false;
    }

    private static void LogFailures(IEnumerable<DatabaseVerificationSummary> summaries)
    {
        foreach (var summary in summaries.Where(s => s.Outcome != DatabaseVerificationOutcome.Passed))
        {
            if (summary.Outcome == DatabaseVerificationOutcome.MigrationFailed)
            {
                Log.Error("Database {database} failed schema migration: {error}", summary.DatabaseName, summary.Message);
            }
            else
            {
                Log.Error("Database {database} failed schema verification with the errors:\n{errors}", summary.DatabaseName, string.Join(Environment.NewLine, summary.FailedObjects));
            }
        }
    }

    // every database of one dialect: a server that won't start fails each of them, otherwise each is migrated and verified
    // on its own so one failure doesn't stop the others getting their result
    [SuppressMessage("Design", "CA1031", Justification = "Whatever stops a server from starting is reported as a failed verification summary so every database gets its result; it is not swallowed")]
    private async Task<List<DatabaseVerificationSummary>> VerifyDialectAsync(Dialect dialect, IEnumerable<GrateDatabaseWithImage> databases, Stopwatch stopwatch, List<SqlDatabaseConnection> results)
    {
        var summaries = new List<DatabaseVerificationSummary>();
        try
        {
            // start a server if there isn't one already running for the dialect
            await this.EnsureServerAsync(dialect).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            var elapsed = stopwatch.Elapsed;
            summaries.AddRange(databases.Select(d => new DatabaseVerificationSummary
            {
                DatabaseName = d.Image.Name,
                Message = e.Message,
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Duration = elapsed
            }));
            return summaries;
        }

        foreach (var grateDatabase in databases)
        {
            summaries.Add(await this.VerifyDatabaseAsync(grateDatabase, stopwatch, results).ConfigureAwait(false));
        }

        return summaries;
    }

    [SuppressMessage("Design", "CA1031", Justification = "Whatever stops a database from verifying is reported as a failed verification summary so every database gets its result; it is not swallowed")]
    private async Task<DatabaseVerificationSummary> VerifyDatabaseAsync(GrateDatabaseWithImage grateDatabase, Stopwatch stopwatch, List<SqlDatabaseConnection> results)
    {
        try
        {
            Log.Information("Running sql migration test for {database}", grateDatabase.Image.Name);
            Log.Debug("---------------------------------------------");
            // create the database image definition
            var db = this.CreateDatabaseImage(grateDatabase);

            // run migrations for this database
            var summary = await db.RunMigrationsAndVerifyAsync(stopwatch).ConfigureAwait(false);

            if (summary.Outcome == DatabaseVerificationOutcome.Passed)
            {
                using var conn = db.GetConnection();

                results.Add(new SqlDatabaseConnection(grateDatabase.Image.Name, conn.ConnectionString));
            }

            return summary;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to verify schemas in {database}", grateDatabase.Image.Name);
            return new DatabaseVerificationSummary
            {
                DatabaseName = grateDatabase.Image.Name,
                Message = e.Message,
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Duration = stopwatch.Elapsed
            };
        }
    }

    private async Task<ISqlTestServer> EnsureServerAsync(Dialect dialect)
    {
        if (!this._servers.TryGetValue(dialect, out var server))
        {
            var engine = this._engineRegistry.GetEngine(dialect);
            Log.Information("Starting a {dialect} test server ({image})", dialect, engine.TestImage);
            server = await engine.CreateTestServerAsync(this._network.Value, engine.TestImage).ConfigureAwait(false);
            await server.Network.CreateAsync().ConfigureAwait(false);
            await server.Container.StartAsync().ConfigureAwait(false);
            this._servers[dialect] = server;
        }

        return server;
    }

    private Database CreateDatabaseImage(GrateDatabaseWithImage database)
    {
        if (!this._servers.TryGetValue(database.Database.Dialect, out var server))
        {
            throw new InvalidOperationException(
                $"No running test server for dialect '{database.Database.Dialect}'. Call {nameof(EnsureServerAsync)} first.");
        }

        var localBase = this._localBaseImageResolver.Resolve(database.Database.LocalBase);

        var builder = this._network.Value.Database(this._fileSystem, server, this._engineRegistry.GetEngine(server.Dialect), this._buildContext.TempDir / "sql" / "Verification Results", database.Image.Name, database.Image.NativeName)
            .WithGrateProject(database.Image.DockerFile, database.Version.ToString(), localBase)
            .WithProductionImage($"{database.Image.FullyQualifiedName}:{database.Database.VerificationTagName}");

        foreach (var databaseSchema in database.Database.Schemas)
        {
            builder = builder.WithVerifiedSchema(databaseSchema);
        }

        foreach (var ignored in database.Database.IgnoredObjects)
        {
            builder = builder.WithIgnoredObject(ignored);
        }

        var db = builder.Build();
        this._databaseInstances[database.Image.Name] = new GrateDatabaseInstance
        {
            Instance = db,
            Database = database.Database
        };
        return db;
    }
}
