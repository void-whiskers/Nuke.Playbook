using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Sql.Action;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.Internal;
using Nuke.Playbook.Sql.TestContainers.Exceptions;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Testing;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;
using VersionSet = Nuke.Playbook.Versioning.VersionSet;

namespace Nuke.Playbook.Sql.Tests;

// SqlService starts a throwaway test server per dialect and runs every changed database's migrations against it. The server
// itself is a Docker container, exercised end to end elsewhere; here the engine is a fake whose server cannot start, which is
// how a missing Docker daemon or an unpullable image shows up.
public sealed class SqlServiceTests : IDisposable
{
    private readonly FakeBuildContext _context = new();
    private readonly TempRepository _repo = new();

    public SqlServiceTests()
    {
        this._context.TempDir = this._repo.Root / "temp";
    }

    public void Dispose() => this._repo.Dispose();

    private SqlService Service(FakeEngineRegistry? registry = null) =>
        new(this._context, registry ?? new FakeEngineRegistry(FailingEngine("no docker daemon")), new FakeBaseImageResolver(), new FileSystem());

    private static VersionedBuildItem Database(string name, Dialect dialect, bool changed = true) =>
        new([
            new GrateDatabaseVerification { Dialect = dialect, VerificationTagName = "verify", Schemas = ["dbo"], IgnoredObjects = [], LocalBase = null },
            new ApplicationImage
            {
                DockerFile = (AbsolutePath)$"/repo/{name}/Dockerfile", Tags = [], Labels = [], BuildArgs = [], RepositoryUrl = "url",
                ArtifactName = new DockerArtifactName(name, name, $"registry/org/{name}", "org"), Name = name,
            },
        ])
        {
            Name = name,
            ItemFolder = (AbsolutePath)$"/repo/{name}",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = changed ? Version.Parse("1.1.0-rc.1") : null },
        };

    private void Items(params VersionedBuildItem[] items) => this._context.BuildItems = TestCore.Items(items);

    [Fact]
    public async Task RunDeploymentVerification_WithNoDatabases_DoesNothing()
    {
        this.Items();

        await this.Service().RunDeploymentVerificationAsync();

        this._context.DatabaseVerificationSummaries.Should().BeEmpty();
    }

    [Fact]
    public async Task RunDeploymentVerification_ForADatabaseThatHasNotChanged_StartsNoServer()
    {
        this.Items(Database("Unchanged", Dialect.Postgres, changed: false));
        var registry = new FakeEngineRegistry(FailingEngine("must not be asked"));

        await this.Service(registry).RunDeploymentVerificationAsync();

        registry.EnginesRequested.Should().BeEmpty();
    }

    [Fact]
    public async Task RunDeploymentVerification_WhenTheTestServerCannotStart_FailsEveryDatabaseOfThatDialect()
    {
        this.Items(Database("Orders", Dialect.Postgres), Database("Billing", Dialect.Postgres));

        var act = () => this.Service().RunDeploymentVerificationAsync();

        (await act.Should().ThrowAsync<VerificationFailedException>()).Which.Message.Should().Contain("One or more databases failed schema testing");
        var summaries = this._context.DatabaseVerificationSummaries!;
        summaries.Select(s => s.DatabaseName).Should().BeEquivalentTo("Orders", "Billing");
        summaries.Should().OnlyContain(s => s.Outcome == DatabaseVerificationOutcome.MigrationFailed && s.Message == "no docker daemon");
    }

    [Fact]
    public async Task RunDeploymentVerification_WhenOneDialectCannotStart_StillReportsTheOthers()
    {
        this.Items(Database("Orders", Dialect.Postgres), Database("Ledger", Dialect.MsSql));
        var registry = new FakeEngineRegistry(FailingEngine("pull failed", Dialect.Postgres), FailingEngine("no licence", Dialect.MsSql));

        var act = () => this.Service(registry).RunDeploymentVerificationAsync();

        await act.Should().ThrowAsync<VerificationFailedException>();
        this._context.DatabaseVerificationSummaries!.Select(s => (s.DatabaseName, s.Message)).Should().BeEquivalentTo([("Orders", "pull failed"), ("Ledger", "no licence")]);
    }

    [Fact]
    public async Task RunDeploymentVerification_WhenADatabaseCannotBeSetUpOnARunningServer_FailsThatDatabaseWithTheReason()
    {
        this.Items(Database("Orders", Dialect.Postgres));
        var service = new SqlService(this._context, new FakeEngineRegistry(StartingEngine()), new FakeBaseImageResolver { Failure = new InvalidOperationException("no such local base") }, new FileSystem());

        var act = () => service.RunDeploymentVerificationAsync();

        await act.Should().ThrowAsync<VerificationFailedException>().ConfigureAwait(true);
        var summary = this._context.DatabaseVerificationSummaries.Should().ContainSingle().Which;
        summary.DatabaseName.Should().Be("Orders");
        summary.Outcome.Should().Be(DatabaseVerificationOutcome.MigrationFailed);
        summary.Message.Should().Be("no such local base");
    }

    [Fact]
    public void TryGetDatabaseByName_ForADatabaseThatWasNeverVerified_IsNotFound()
    {
        this.Service().TryGetDatabaseByName("Unknown", out var database).Should().BeFalse();

        database.Should().BeNull();
    }

    // a server that starts without docker: the network and the container accept being created and started and do nothing (substitutes
    // answer Task-returning calls with completed tasks)
    private static ISqlTestServer StartedServer()
    {
        var server = Substitute.For<ISqlTestServer>();
        server.Container.Returns(Substitute.For<IContainer>());
        server.Network.Returns(Substitute.For<INetwork>());
        server.Dialect.Returns(Dialect.Postgres);
        server.CreateDatabaseConnectionString(Arg.Any<string>()).Returns(call => $"db={call.Arg<string>()}");
        return server;
    }

    private static IDatabaseEngine StartingEngine()
    {
        var engine = Substitute.For<IDatabaseEngine>();
        engine.Dialect.Returns(Dialect.Postgres);
        engine.TestImage.Returns("test/image:1");
        var server = StartedServer();
        engine.CreateTestServerAsync(Arg.Any<INetwork>(), Arg.Any<string>()).Returns(server);
        return engine;
    }

    private static IDatabaseEngine FailingEngine(string failure, Dialect dialect = Dialect.Postgres)
    {
        var engine = Substitute.For<IDatabaseEngine>();
        engine.Dialect.Returns(dialect);
        engine.TestImage.Returns("test/image:1");
        engine.CreateTestServerAsync(Arg.Any<INetwork>(), Arg.Any<string>()).ThrowsAsync(new InvalidOperationException(failure));
        return engine;
    }

    private sealed class FakeBaseImageResolver : ILocalBaseImageResolver
    {
        public Exception? Failure { get; init; }

        public string? Resolve(string? localBase) => this.Failure is null ? localBase : throw this.Failure;
    }

    private sealed class FakeEngineRegistry : ISqlEngineRegistry
    {
        private readonly IDatabaseEngine[] _engines;

        public FakeEngineRegistry(params IDatabaseEngine[] engines)
        {
            this._engines = engines;
        }

        public List<Dialect> EnginesRequested { get; } = [];

        public bool HasEngine(Dialect dialect) => this._engines.Any(e => e.Dialect == dialect);

        public IDatabaseEngine GetEngine(Dialect dialect)
        {
            this.EnginesRequested.Add(dialect);
            return this._engines.Single(e => e.Dialect == dialect || this._engines.Length == 1);
        }
    }
}
