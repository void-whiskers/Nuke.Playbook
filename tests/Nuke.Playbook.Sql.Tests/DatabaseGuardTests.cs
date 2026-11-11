using System;
using System.Diagnostics;
using System.IO.Abstractions.TestingHelpers;
using System.Threading.Tasks;
using AwesomeAssertions;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using NSubstitute;
using Nuke.Common.IO;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.TestContainers;
using Nuke.Playbook.Sql.TestContainers.Internal;
using Nuke.Playbook.Testing;
using Xunit;

namespace Nuke.Playbook.Sql.Tests;

// A Database is handed the engine of its dialect, so building one needs no container and no running server: these are the guards that
// refuse to use a database whose test server is not up, or that has not been migrated yet.
public sealed class DatabaseGuardTests
{
    private static Database DatabaseOn(TestcontainersStates serverState, MockFileSystem? fileSystem = null, AbsolutePath? resultsDirectory = null)
    {
        var container = Substitute.For<IContainer>();
        container.Name.Returns("sql-server");
        container.State.Returns(serverState);

        var server = Substitute.For<ISqlTestServer>();
        server.Container.Returns(container);
        server.Dialect.Returns(Dialect.Postgres);
        server.CreateDatabaseConnectionString(Arg.Any<string>()).Returns("connection string");

        fileSystem ??= new MockFileSystem();
        var databaseBuilder = new DatabaseBuilder(server, Substitute.For<IDatabaseEngine>(), resultsDirectory ?? (AbsolutePath)"/repo/results", "orders", Substitute.For<INetwork>(), "orders-image", fileSystem);
        var grateBuilder = new GrateDatabaseBuilder(databaseBuilder, Substitute.For<IFutureDockerImage>(), (AbsolutePath)"/repo/orders", fileSystem);

        return grateBuilder.Build();
    }

    [Fact]
    public void ADatabase_UsesTheEngineItWasGiven()
    {
        var engine = Substitute.For<IDatabaseEngine>();
        var server = Substitute.For<ISqlTestServer>();
        server.Container.Returns(Substitute.For<IContainer>());
        var fileSystem = new MockFileSystem();
        var databaseBuilder = new DatabaseBuilder(server, engine, (AbsolutePath)"/repo/results", "orders", Substitute.For<INetwork>(), "orders-image", fileSystem);

        var database = new GrateDatabaseBuilder(databaseBuilder, Substitute.For<IFutureDockerImage>(), (AbsolutePath)"/repo/orders", fileSystem).Build();

        database.Engine.Should().BeSameAs(engine);
    }

    [Fact]
    public void GetConnection_WhenTheServerContainerIsNotRunning_Refuses()
    {
        var database = DatabaseOn(TestcontainersStates.Exited);

        var act = () => database.GetConnection();

        act.Should().Throw<InvalidOperationException>().WithMessage("The sql test server container 'sql-server' is not running.");
    }

    [Fact]
    public void GetConnection_BeforeTheMigrationsHaveRun_Refuses()
    {
        var database = DatabaseOn(TestcontainersStates.Running);

        var act = () => database.GetConnection();

        act.Should().Throw<InvalidOperationException>().WithMessage("The database has not been initialized in the sql test server.");
    }

    [Fact]
    public async Task RunMigrationsAndVerify_WhenTheServerContainerIsNotRunning_Refuses()
    {
        var database = DatabaseOn(TestcontainersStates.Exited);

        var act = () => database.RunMigrationsAndVerifyAsync(new Stopwatch());

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("The sql test server container 'sql-server' is not running.");
    }

    [Fact]
    public void WriteSummary_PutsTheJsonInTheDirectoryTheDatabaseWasGiven_NamedAfterTheDatabase()
    {
        var fileSystem = new MockFileSystem();
        var database = DatabaseOn(TestcontainersStates.Running, fileSystem, (AbsolutePath)"/temp/sql/Verification Results");
        var summary = new DatabaseVerificationSummary { DatabaseName = "orders", Outcome = DatabaseVerificationOutcome.Passed, TotalObjects = 3, Passed = 3 };

        database.WriteSummary(summary);

        var written = fileSystem.File.ReadAllText(fileSystem.Path.GetFullPath("/temp/sql/Verification Results/orders.json"));
        written.Should().Contain("\"orders\"").And.Contain("3");
        fileSystem.AllFiles.Should().ContainSingle("nothing else is written");
    }
}
