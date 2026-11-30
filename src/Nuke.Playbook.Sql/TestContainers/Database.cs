using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Docker.DotNet;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Microsoft.Extensions.Logging.Abstractions;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Playbook.File;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.TestContainers.Exceptions;
using Nuke.Playbook.Sql.TestContainers.Internal;
using Nuke.Playbook.Testing;
using Serilog;

namespace Nuke.Playbook.Sql.TestContainers;

public sealed partial class Database
{
    public const string ContainerFileBase = "/app/db";


    // shared with ISql.ReadDatabaseVerificationSummaries so the enum converter matches on both ends -
    // without it, deserializing the string values this writes back into the enum would throw
    internal static readonly JsonSerializerOptions VerificationSummaryOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly DirectoryInfo? _additionalScriptsDir;
    private readonly string? _baseImage;
    private readonly string _dockerConnectionString;
    private readonly IFileSystem _fileSystem;
    private readonly AbsolutePath _verificationResultsDirectory;
    private readonly IFutureDockerImage _mainImage;
    private readonly INetwork _network;
    private readonly AbsolutePath _projectFolder;
    private readonly ISqlTestServer _server;
    private bool _initialised;

    internal Database(GrateDatabaseBuilder builder, IFileSystem fileSystem)
    {
        this._server = builder.Server;
        this._mainImage = builder.Image;
        this._baseImage = builder.BaseVersionImageName;
        this._network = builder.Network;
        this._additionalScriptsDir = builder.AdditionalScriptsDir;
        this._projectFolder = builder.ProjectFolder;
        this._fileSystem = fileSystem;

        this._dockerConnectionString = this._server.CreateDatabaseConnectionString(builder.Name);

        this.Name = builder.Name;
        this.VerifiedSchemas = builder.VerifiedSchemas;
        this.IgnoredObjects = builder.IgnoredObjects;
        this.Engine = builder.Engine;
        this._verificationResultsDirectory = builder.VerificationResultsDirectory;
    }

    public string Name { get; }
    public IReadOnlyCollection<string> VerifiedSchemas { get; }
    public IReadOnlyCollection<(string Schema, string Object)> IgnoredObjects { get; }
    public IDatabaseEngine Engine { get; }

    [GeneratedRegex("has grated your database|exception|error", RegexOptions.IgnoreCase | RegexOptions.Compiled, 1000, "en-GB")]
    private static partial Regex WaitForGrateRegex();

    public DbConnection GetConnection()
    {
        if (this._server.Container.State != TestcontainersStates.Running)
        {
            throw new InvalidOperationException($"The sql test server container '{this._server.Container.Name}' is not running.");
        }

        if (!this._initialised)
        {
            throw new InvalidOperationException("The database has not been initialized in the sql test server.");
        }

        return this._server.CreateHostConnection(this.Name);
    }

    /// <summary>
    /// Brings the database up as it is in production, by running the latest production image into it: no local image is built, nothing local is migrated and
    /// nothing is verified. For a database that has not changed, so what is in production is what is in the repository.
    /// </summary>
    public async Task StartFromProductionImageAsync()
    {
        if (this._server.Container.State != TestcontainersStates.Running)
        {
            throw new InvalidOperationException($"The sql test server container '{this._server.Container.Name}' is not running.");
        }

        await this.RunBaseImageAsync().ConfigureAwait(false);
        this._initialised = true;
    }

    public async Task<DatabaseVerificationSummary> RunMigrationsAndVerifyAsync(Stopwatch stopwatch)
    {
        ArgumentNullException.ThrowIfNull(stopwatch);
        if (this._server.Container.State != TestcontainersStates.Running)
        {
            throw new InvalidOperationException($"The sql test server container '{this._server.Container.Name}' is not running.");
        }

        DatabaseVerificationSummary summary;
        stopwatch.Restart();

        // run base image first
        await this.RunBaseImageAsync().ConfigureAwait(false);

        var (localContainer, skippedVerification) = await this.CreateLocalContainerAsync().ConfigureAwait(false);

        Log.Debug("Running local migration image for {database} from folder: {folder}", this.Name, NukeBuild.RootDirectory.GetRelativePathTo(this._projectFolder));
        Log.Debug("---------------------------------------------");
        // run the grate deployment of local files with any changes + extras
        try
        {
            await this.RunGrateContainerAsync(localContainer, true).ConfigureAwait(false);
        }
        catch (VerificationFailedException ex)
        {
            summary = new DatabaseVerificationSummary
            {
                DatabaseName = this.Name,
                Outcome = DatabaseVerificationOutcome.MigrationFailed,
                Message = ex.Message,
                Duration = stopwatch.Elapsed,
            };
            this.WriteSummary(summary);
            return summary;
        }

        // the db and schemas are ready for use!
        this._initialised = true;

        // if we are verifying any schemas, run the verification as part of the start process.
        if (this.VerifiedSchemas.Count == 0)
        {
            summary = this.PassedSummary(stopwatch, "No schemas verified, migrations passed");
        }
        else if (skippedVerification)
        {
            summary = this.PassedSummary(stopwatch, $"Schema Verification not implemented for dialect: {this._server.Dialect}");
        }
        else
        {
            Log.Debug("Verifying schemas in {database} : {schemas}", this.Name, string.Join(", ", this.VerifiedSchemas.Select(s => $"[{s}]")));
            Log.Debug("Connection string: {connstring}", this._server.GetHostAdminConnectionString());
            Log.Debug("---------------------------------------------");
            summary = await this.RunVerificationTestsAsync(stopwatch).ConfigureAwait(false);
        }

        this.WriteSummary(summary);
        return summary;
    }

    // the grate container for the local migrations, with the verification scripts in when schemas are being verified
    private async Task<(ContainerBuilder Container, bool SkippedVerification)> CreateLocalContainerAsync()
    {
        Log.Information("Creating local migration image for {database}", this.Name);
        Log.Debug("---------------------------------------------");
        // make the main image
        await this._mainImage.CreateAsync().ConfigureAwait(false);

        // create a grate container for it
        var localContainer = this.CreateDefaultGrateContainer(this._mainImage);

        // add in int test scripts if defined
        if (this._additionalScriptsDir != null)
        {
            localContainer = localContainer.WithResourceMapping(this._additionalScriptsDir, ContainerFileBase);
        }

        // if we are verifying any schemas, load the database verification tools in
        return this.VerifiedSchemas.Count > 0
            ? await this.AddVerificationScriptsAsync(localContainer).ConfigureAwait(false)
            : (localContainer, false);
    }

    private async Task RunBaseImageAsync()
    {
        if (string.IsNullOrEmpty(this._baseImage))
        {
            return;
        }

        Log.Information("Running latest production image into database {database} from image: {baseImage}", this.Name, this._baseImage);
        Log.Debug("---------------------------------------------");
        var image = new DockerImage(this._baseImage);

        var baseContainer = this.CreateDefaultGrateContainer(image);

        await this.RunGrateContainerAsync(baseContainer, false).ConfigureAwait(false);
    }

    // the container with the verification scripts in, and whether the dialect has none to add (verification is then skipped)
    private async Task<(ContainerBuilder Container, bool Skipped)> AddVerificationScriptsAsync(ContainerBuilder container)
    {
        try
        {
            return (await this.Engine.AddVerificationScriptsAsync(container).ConfigureAwait(false), false);
        }
        catch (NotImplementedException)
        {
            Log.Warning("Dialect {dialect} has not yet implemented required objects for schema verification.", this._server.Dialect);
            return (container, true);
        }
    }

    private DatabaseVerificationSummary PassedSummary(Stopwatch stopwatch, string message) =>
        new()
        {
            Outcome = DatabaseVerificationOutcome.Passed,
            DatabaseName = this.Name,
            TotalObjects = 0,
            Passed = 0,
            Failed = 0,
            Skipped = 0,
            FailedObjects = [],
            Duration = stopwatch.Elapsed,
            Message = message
        };

    public void WriteSummary(DatabaseVerificationSummary summary)
    {
        var jsonSummary = JsonSerializer.Serialize(summary, VerificationSummaryOptions);

        Log.Debug("Database verification results for {database} :{newline}{jsonSummary}", this.Name, Environment.NewLine, jsonSummary);

        var summaryFile = this._verificationResultsDirectory / $"{this.Name}.json";
        this._fileSystem.SafeWriteAllText(summaryFile, jsonSummary);
    }

    private ContainerBuilder CreateDefaultGrateContainer(IImage image)
    {
        // create a container for the image
        var containerBuilder = new ContainerBuilder(image)
            .WithNetwork(this._network)
            .WithNetworkAliases(this._server.NetworkAlias)
            .WithLogger(NullLogger.Instance)
            .WithEnvironment(
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    { "APP_CONNSTRING", this._dockerConnectionString },
                    { "ADMIN_CONNSTRING", this._server.AdminConnectionString },
                    { "DATABASE_TYPE", this._server.Dialect.ToGrateDatabaseType() },
                    { "TARGET_ENV", "DEV" },
                })
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(WaitForGrateRegex(), s => s.WithMode(WaitStrategyMode.OneShot)));

        return containerBuilder;
    }

    [SuppressMessage("Usage", "CA2254", Justification = "We have to forward log output this way from containers.")]
    private async Task RunGrateContainerAsync(ContainerBuilder containerBuilder, bool localScripts)
    {
        IContainer container;
        try
        {
            container = containerBuilder.Build();

            await container.StartAsync().ConfigureAwait(false);
        }
        catch (DockerApiException dae) when (!localScripts && IsMissingImage(dae))
        {
            // base image was not found, we are probably running for the first time. Some registries report this
            // as a 404, others (e.g. after a manifest lookup) return a 500 with "manifest unknown" in the body -
            // both mean the same thing here, so treat them the same.
            Log.Information("Skipping base image for database {Name}, this must be a new image", this.Name);
            return;
        }

        var exitCode = await container.GetExitCodeAsync().ConfigureAwait(false);
        Log.Debug("migration container exit code: {exitCode}", exitCode);

        (var stdOut, var stdErr) = await container.GetLogsAsync().ConfigureAwait(false);

        foreach (var line in stdOut.Split(Environment.NewLine))
        {
            Log.Debug(line);
        }

        if (!string.IsNullOrWhiteSpace(stdErr))
        {
            Log.Error("Deployment verification failed for database {database}", this.Name);
            foreach (var line in stdErr.Split(Environment.NewLine))
            {
                Log.Error(line);
            }

            // only crash if we are running the local changes, if the main image is broken we don't want to break builds.
            if (localScripts)
            {
                throw new VerificationFailedException(
                    $"Local database migrations did not execute successfully (DB: {this.Name})");
            }
        }
    }

    private static bool IsMissingImage(DockerApiException dae) =>
        dae.StatusCode == HttpStatusCode.NotFound ||
        (dae.ResponseBody?.Contains("manifest unknown", StringComparison.OrdinalIgnoreCase) ?? false);
}
