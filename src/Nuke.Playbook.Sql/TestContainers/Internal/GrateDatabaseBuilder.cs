using System.IO.Abstractions;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Nuke.Common.IO;
using Nuke.Playbook.Sql.Engine;
using Serilog;

namespace Nuke.Playbook.Sql.TestContainers.Internal;

internal class GrateDatabaseBuilder : IGrateDatabaseBuilder
{
    private readonly IFileSystem _fileSystem;
    private readonly HashSet<(string, string)> _ignoredObjects = new HashSet<(string, string)>();
    private readonly HashSet<string> _verifiedSchemas = new HashSet<string>(StringComparer.Ordinal);

    public GrateDatabaseBuilder(DatabaseBuilder databaseBuilder, IFutureDockerImage image, AbsolutePath projectFolder, IFileSystem fileSystem)
    {
        this.Server = databaseBuilder.Server;
        this.Engine = databaseBuilder.Engine;
        this.VerificationResultsDirectory = databaseBuilder.VerificationResultsDirectory;
        this.Name = databaseBuilder.Name;
        this.Network = databaseBuilder.Network;
        this.Image = image;
        this.ProjectFolder = projectFolder;
        this._fileSystem = fileSystem;
    }

    public ISqlTestServer Server { get; }
    public IDatabaseEngine Engine { get; }
    public AbsolutePath VerificationResultsDirectory { get; }
    public string Name { get; }
    public IFutureDockerImage Image { get; }
    public string? BaseVersionImageName { get; private set; }
    public INetwork Network { get; }
    public DirectoryInfo? AdditionalScriptsDir { get; private set; }
    public IReadOnlyCollection<string> VerifiedSchemas => this._verifiedSchemas;
    public IReadOnlyCollection<(string, string)> IgnoredObjects => this._ignoredObjects;

    public AbsolutePath ProjectFolder { get; }

    public IGrateDatabaseBuilder WithProductionImage(string imageName)
    {
        this.BaseVersionImageName = imageName;
        return this;
    }

    public IGrateDatabaseBuilder WithVerifiedSchema(string schema)
    {
        this._verifiedSchemas.Add(schema);
        return this;
    }

    public IGrateDatabaseBuilder WithIgnoredObject(string objectName)
    {
        var split = objectName.Split('.');
        if (split?.Length != 2)
        {
            Log.Warning("ignored object '{objectName}' is not in the expected format 'schema.object', skipping", objectName);
            return this;
        }

        this._ignoredObjects.Add((split[0], split[1]));
        return this;
    }

    public IGrateDatabaseBuilder WithVerifiedSchemaExcludingObjects(string schema, params string[]? ignored)
    {
        this._verifiedSchemas.Add(schema);

        foreach (var ignoredObject in ignored?.Select(i => (schema, i)) ?? [])
        {
            this._ignoredObjects.Add(ignoredObject);
        }

        return this;
    }

    public Database Build()
    {
        var db = new Database(this, this._fileSystem);
        return db;
    }
}
