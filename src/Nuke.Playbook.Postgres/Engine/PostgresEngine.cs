using System.IO.Abstractions;
using Dapper;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Nuke.Common.IO;
using Nuke.Playbook.File;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Postgres.TestContainers;
using Nuke.Playbook.Postgres.TestContainers.Files.DatabaseVerification;
using Nuke.Playbook.Postgres.TestContainers.Files.PlpgsqlCheckImage;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.TestContainers;

namespace Nuke.Playbook.Postgres.Engine;

internal sealed class PostgresEngine : IDatabaseEngine
{
    // the plain, official postgres image - it doesn't ship plpgsql_check, so CreateTestServerAsync layers
    // it on top on the fly (see postgres.dockerfile) rather than relying on a third-party image like
    // supabase/postgres, which proved unreliable to pull/start.
    public const string DefaultImage = "postgres:16";

    private const string DockerfileName = "postgres.dockerfile";

    //lang=sql
    private const string GetSchemaQuery = """
                                          SELECT schema_name FROM information_schema.schemata
                                          WHERE schema_name NOT IN ('pg_catalog', 'information_schema') AND schema_name NOT LIKE 'pg_%'
                                          """;

    // relates to folder structure of embedded resources (TestContainers/Files/DatabaseVerification)
    // @formatter:off
    private static readonly string[][] _verificationScriptPaths =
    [
        ["runBeforeUp", "db_verify", "DatabaseVerification_Schema.sql"],
        ["up", "db_verify", "00.CreateTable_OwnedSchema.sql"],
        ["up", "db_verify", "01.CreateTable_IgnoreList.sql"],
        ["up", "db_verify", "02.CreateTable_ScannedObject.sql"],
        ["sprocs", "db_verify", "AddIgnoredItem.sql"],
        ["sprocs", "db_verify", "AddOwnedSchema.sql"],
        ["sprocs", "db_verify", "RunVerificationTests.sql"],
        ["sprocs", "db_verify", "VerifyOwnedSchema.sql"],
    ];
    // @formatter:on
    private readonly IFileSystem _fileSystem;

    private readonly AbsolutePath _tempDir;

    public PostgresEngine(string testImage, AbsolutePath tempDir, IFileSystem fileSystem)
    {
        this.TestImage = testImage;
        this._tempDir = tempDir;
        this._fileSystem = fileSystem;
    }

    public Dialect Dialect => Dialect.Postgres;
    public string TestImage { get; }
    public string EfProviderPackageName => "Npgsql.EntityFrameworkCore.PostgreSQL";

    public IVerificationQueries VerificationQueries { get; } = new PostgresVerificationQueries();

    public async Task<ISqlTestServer> CreateTestServerAsync(INetwork network, string image)
    {
        const string user = "postgres";
        var password = SqlPasswordGenerator.GeneratePassword(user);

        var plpgsqlCheckImage = await this.BuildPlpgsqlCheckImageAsync(image).ConfigureAwait(false);

        return new PostgresTestServer(network, user, password, plpgsqlCheckImage);
    }

    public async Task<IReadOnlyCollection<string>> GetSchemasAsync(Database database)
    {
        ArgumentNullException.ThrowIfNull(database);
        var connection = database.GetConnection();
        await using var _ = connection.ConfigureAwait(false);
        var schemas = await connection.QueryAsync<string>(GetSchemaQuery).ConfigureAwait(false);
        return schemas.ToArray();
    }

    public async Task<ContainerBuilder> AddVerificationScriptsAsync(ContainerBuilder container)
    {
        ArgumentNullException.ThrowIfNull(container);
        var tempDir = this._tempDir / "sql" / "DatabaseVerification" / this.Dialect.ToString();

        this._fileSystem.CreateOrCleanDirectory(tempDir);

        foreach (var scriptNameSegments in _verificationScriptPaths)
        {
            var embeddedResourceName = string.Join('.', scriptNameSegments);
            var filePath = tempDir;
            foreach (var scriptNameSegment in scriptNameSegments)
            {
                filePath /= scriptNameSegment;
            }

            var fileContent = EmbeddedResources.GetResource<DatabaseVerificationScripts>(embeddedResourceName);
            await this._fileSystem.SafeWriteAllTextAsync(filePath, fileContent).ConfigureAwait(false);
        }

        return container.WithResourceMapping(tempDir, Database.ContainerFileBase);
    }

    // builds a throwaway image on top of `baseImage` with plpgsql_check layered in - see
    // postgres.dockerfile. Built per test run rather than pulled pre-built, so any postgres image
    // can be used as the base without needing plpgsql_check preinstalled.
    private async Task<IFutureDockerImage> BuildPlpgsqlCheckImageAsync(string baseImage)
    {
        var tempDir = this._tempDir / "sql" / "DatabaseVerification" / "PlpgsqlCheckImage";
        this._fileSystem.CreateOrCleanDirectory(tempDir);

        var dockerfileContent = EmbeddedResources.GetResource<PlpgsqlCheckImageFiles>(DockerfileName);
        await this._fileSystem.File.WriteAllTextAsync(tempDir / DockerfileName, dockerfileContent).ConfigureAwait(false);

        var futureImage = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(tempDir.ToString())
            .WithDockerfile(DockerfileName)
            .WithBuildArgument("BASE_IMAGE", baseImage)
            .WithCleanUp(true)
            .Build();

        await futureImage.CreateAsync().ConfigureAwait(false);

        return futureImage;
    }
}
