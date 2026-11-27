using System.IO.Abstractions;
using Dapper;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Nuke.Common.IO;
using Nuke.Playbook.File;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.TestContainers;
using Nuke.Playbook.SqlServer.TestContainers;
using Nuke.Playbook.SqlServer.TestContainers.Files.DatabaseVerification;

namespace Nuke.Playbook.SqlServer.Engine;

internal sealed class SqlServerEngine : IDatabaseEngine
{
    //lang=sql
    private const string GetSchemaQuery = """
                                          SELECT name FROM sys.schemas
                                          """;

    // pinned to a specific CU release rather than a floating tag (e.g. `:latest` or `:2022-latest`)
    // so that test runs are reproducible; bump deliberately when a newer CU is verified to work.
    public const string DefaultImage = "mcr.microsoft.com/mssql/server:2025-CU7-ubuntu-22.04";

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

    public SqlServerEngine(string testImage, AbsolutePath tempDir, IFileSystem fileSystem)
    {
        this.TestImage = testImage;
        this._tempDir = tempDir;
        this._fileSystem = fileSystem;
    }


    public Dialect Dialect => Dialect.MsSql;

    public string TestImage { get; }

    public string EfProviderPackageName => "Microsoft.EntityFrameworkCore.SqlServer";

    public IVerificationQueries VerificationQueries { get; } = new SqlServerVerificationQueries();

    public Task<ISqlTestServer> CreateTestServerAsync(INetwork network, string image)
    {
        const string user = "sa";
        var password = SqlPasswordGenerator.GeneratePassword(user);
        return Task.FromResult<ISqlTestServer>(new SqlServerTestServer(network, user, password, image));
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
}
