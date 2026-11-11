using System.IO.Abstractions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Microsoft.Extensions.Logging.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Sql.Engine;

namespace Nuke.Playbook.Sql.TestContainers.Internal;

internal class DatabaseBuilder : IDatabaseBuilder
{
    private readonly IFileSystem _fileSystem;

    public DatabaseBuilder(ISqlTestServer server, IDatabaseEngine engine, AbsolutePath verificationResultsDirectory, string name, INetwork network, string imageName, IFileSystem fileSystem)
    {
        this.Server = server;
        this.Engine = engine;
        this.VerificationResultsDirectory = verificationResultsDirectory;
        this.Name = name;
        this.Network = network;
        this.ImageName = imageName;
        this._fileSystem = fileSystem;
    }

    public ISqlTestServer Server { get; }
    public IDatabaseEngine Engine { get; }
    public AbsolutePath VerificationResultsDirectory { get; }
    public string Name { get; }
    public string ImageName { get; }
    public INetwork Network { get; }


    public IGrateDatabaseBuilder WithGrateProject(string dockerFilePath, string version, string? localBase)
    {
        if (string.IsNullOrWhiteSpace(this.Server.NetworkAlias))
        {
            throw new InvalidOperationException("Sql test server requires a network alias to be set to run grate projects.");
        }

        var dockerFileName = this._fileSystem.Path.GetFileName(dockerFilePath);
        var dockerFileDirectory = this._fileSystem.Path.GetDirectoryName(dockerFilePath)!; // a docker file path always has a directory

        if (!this._fileSystem.File.Exists(dockerFilePath))
        {
            throw new FileNotFoundException($"Could not find file at '{dockerFilePath}'");
        }

        var imageBuilder = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(dockerFileDirectory)
            .WithDockerfile(dockerFileName)
            .WithBuildArgument("package_name", this.ImageName)
            .WithBuildArgument("package_version", version ?? "LocalMigration")
            .WithLogger(NullLogger.Instance);

        if (!string.IsNullOrWhiteSpace(localBase))
        {
            imageBuilder = imageBuilder.WithBuildArgument("base_image", localBase);
        }

        return new GrateDatabaseBuilder(this, imageBuilder.Build(), dockerFileDirectory, this._fileSystem);
    }
}
