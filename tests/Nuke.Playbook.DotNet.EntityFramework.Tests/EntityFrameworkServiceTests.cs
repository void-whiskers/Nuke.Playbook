using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.DotNet.EntityFramework.Cli;
using Nuke.Playbook.DotNet.EntityFramework.Component;
using Nuke.Playbook.DotNet.EntityFramework.Internal;
using Nuke.Playbook.Sql;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.DotNet.EntityFramework.Tests;

// What scaffolding decides before and around the entity framework tooling: which contexts it generates, against which database,
// where the files go, and what it refuses - with the tooling and the databases faked and the file system in memory.
public class EntityFrameworkServiceTests
{
    private readonly FakeEntityFrameworkCli _cli = new();
    private readonly FakeBuildContext _context = new();
    private readonly MockFileSystem _fileSystem = new();
    private readonly FakeSqlService _sql = new();

    private EntityFrameworkService Service(string configuration = "Release") =>
        new(this._context, this._sql, this._cli, new DotNetSettings
        {
            Configuration = configuration,
            DotnetTempDirectory = (AbsolutePath)"/tmp",
            NuGetPackageDirectory = (AbsolutePath)"/tmp",
            NuGetPromoteDirectory = (AbsolutePath)"/tmp",
        }, this._fileSystem);

    private static VersionedBuildItem Item(string name, string database = "Db", bool changed = true, string? modelsPath = null, string? modelsNamespace = null,
        string? contextNamespace = null, bool noPlural = false, params string[] schemas) =>
        new([new ContextGeneration
        {
            ProjectFile = (AbsolutePath)$"/repo/{name}/{name}.csproj",
            DatabaseName = database,
            ContextPath = "Data",
            ModelsPath = modelsPath,
            ModelsNamespace = modelsNamespace,
            ContextName = $"{name}Context",
            Schemas = schemas.Length == 0 ? ["dbo"] : schemas,
            Framework = "net8.0",
            ContextNamespace = contextNamespace,
            NoPlural = noPlural,
        }])
        {
            Name = name,
            ItemFolder = (AbsolutePath)$"/repo/{name}",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = changed ? new Version(1, 1, 0) : null },
        };

    private void Items(params VersionedBuildItem[] items) => this._context.BuildItems = TestCore.Items(items);

    // ---- which contexts --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Scaffold_WithNoContextsToGenerate_DoesNothing()
    {
        this.Items();

        await this.Service().ScaffoldAsync();

        this._cli.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Scaffold_ForAContextWhoseProjectHasNotChanged_DoesNothing()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data", changed: false));

        await this.Service().ScaffoldAsync();

        this._cli.Requests.Should().BeEmpty();
    }


    [Fact]
    public async Task Scaffold_AsksForTheDatabasesOfTheContextsItGenerates_EvenWhenTheDatabasesHaveNotChanged()
    {
        this._sql.Has("Db", "dbo");
        this._sql.Has("Other", "dbo");
        this.Items(Item("Data", database: "Db"), Item("More", database: "Db"), Item("Other", database: "Other", changed: false));

        await this.Service().ScaffoldAsync();

        this._sql.Ensured.Should().Equal("Db");
    }
    [Fact]
    public async Task Scaffold_ForADatabaseTheBuildDoesNotHave_ReportsEveryContextThatNamesOne()
    {
        this.Items(Item("First", "Missing"), Item("Second", "Absent"));

        var act = () => this.Service().ScaffoldAsync();

        var failure = (await act.Should().ThrowAsync<AggregateException>()).Which;
        failure.InnerExceptions.Select(e => e.Message).Should().Equal(
            "[First.csproj] Could not locate a database called 'Missing' in the build, have you got the right package name listed?",
            "[Second.csproj] Could not locate a database called 'Absent' in the build, have you got the right package name listed?");
        this._cli.Requests.Should().BeEmpty();
    }

    // ---- what it asks the tooling for ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Scaffold_AsksForTheContextAndModelsToBeGeneratedFromTheDatabase()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data"));

        await this.Service().ScaffoldAsync();

        var request = this._cli.Requests.Should().ContainSingle().Which;
        request.Connection.Should().Be("Server=Db");
        request.Provider.Should().Be("Provider.Db");
        request.Configuration.Should().Be("Release");
        request.NoPluralize.Should().BeFalse();
        request.ContextName.Should().Be("DataContext");
        request.Schemas.Should().Equal("dbo");
        request.ContextNamespace.Should().Be("Data.Data", "the project's name, then the context's folder");
        request.ContextPath.Should().Be((AbsolutePath)"/repo/Data/Data");
        request.ModelsPath.Should().Be((AbsolutePath)"/repo/Data/Data/Models", "the models go in a folder under the context unless told otherwise");
        request.Project.Should().Be((AbsolutePath)"/repo/Data/Data.csproj");
        request.ModelsNamespace.Should().BeNull();
    }

    [Fact]
    public async Task Scaffold_TakesTheNamespacePluralisationAndConfigurationItIsGiven()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data", contextNamespace: "My.Context", modelsNamespace: "My.Models", noPlural: true));

        await this.Service(configuration: "Debug").ScaffoldAsync();

        var request = this._cli.Requests.Should().ContainSingle().Which;
        request.ContextNamespace.Should().Be("My.Context");
        request.ModelsNamespace.Should().Be("My.Models");
        request.NoPluralize.Should().BeTrue();
        request.Configuration.Should().Be("Debug");
    }

    [Fact]
    public async Task Scaffold_AModelsFolderInsideTheProject_IsUsedWithoutANamespace()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data", modelsPath: "Entities"));

        await this.Service().ScaffoldAsync();

        this._cli.Requests.Should().ContainSingle().Which.ModelsPath.Should().Be((AbsolutePath)"/repo/Data/Entities");
    }

    [Fact]
    public async Task Scaffold_CreatesTheFoldersAndMarksTheGeneratedCodeAsGenerated()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data"));

        await this.Service().ScaffoldAsync();

        this._fileSystem.Directory.Exists("/repo/Data/Data").Should().BeTrue();
        this._fileSystem.Directory.Exists("/repo/Data/Data/Models").Should().BeTrue();
        this._fileSystem.File.Exists("/repo/Data/Data/.editorconfig").Should().BeTrue();
        this._fileSystem.File.Exists("/repo/Data/Data/Models/.editorconfig").Should().BeTrue();
    }

    // ---- what it refuses -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Scaffold_ForSchemasTheDatabaseDoesNotHave_Refuses_AndStillGeneratesTheOtherContexts()
    {
        this._sql.Has("Db", "dbo", "sales");
        this.Items(Item("Bad", schemas: ["dbo", "hr", "finance"]), Item("Good", schemas: ["sales"]));

        var act = () => this.Service().ScaffoldAsync();

        var failure = (await act.Should().ThrowAsync<AggregateException>()).Which;
        failure.InnerExceptions.Should().ContainSingle().Which.Message.Should().Be(
            "[Bad.csproj] Database [Db] does not contain missing schemas [hr,finance]. It supports the following schemas [dbo,sales]");
        this._cli.Requests.Select(r => r.ContextName).Should().Equal("GoodContext");
    }

    [Fact]
    public async Task Scaffold_AModelsFolderOutsideTheProject_NeedsANamespace()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data", modelsPath: "../Shared/Models"));

        var act = () => this.Service().ScaffoldAsync();

        var failure = (await act.Should().ThrowAsync<AggregateException>()).Which;
        failure.InnerExceptions.Should().ContainSingle().Which.Message.Should().Contain("is moving away from current project and you must also provide a namespace");
        this._cli.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Scaffold_AModelsFolderOutsideTheProject_WithANamespace_IsAllowed()
    {
        this._sql.Has("Db", "dbo");
        this.Items(Item("Data", modelsPath: "../Shared/Models", modelsNamespace: "Shared.Models"));

        await this.Service().ScaffoldAsync();

        this._cli.Requests.Should().ContainSingle().Which.ModelsNamespace.Should().Be("Shared.Models");
    }

    // ---- fakes -----------------------------------------------------------------------------------------------------------------

    private sealed class FakeEntityFrameworkCli : IEntityFrameworkCli
    {
        public List<ScaffoldRequest> Requests { get; } = [];

        public void Scaffold(ScaffoldRequest request) => this.Requests.Add(request);
    }

    private sealed class FakeSqlService : ISqlService
    {
        private readonly Dictionary<string, IVerifiedDatabase> _databases = [];

        public Task RunDeploymentVerificationAsync() => Task.CompletedTask;

        public List<string> Ensured { get; } = [];

        public Task EnsureDatabasesAsync(IReadOnlyCollection<string> names)
        {
            this.Ensured.AddRange(names);
            return Task.CompletedTask;
        }

        public bool TryGetDatabaseByName(string name, [NotNullWhen(true)] out IVerifiedDatabase? database) =>
            this._databases.TryGetValue(name, out database);

        public void Has(string name, params string[] schemas) => this._databases[name] = new Database(name, schemas);
    }

    private sealed class Database : IVerifiedDatabase
    {
        private readonly string _name;
        private readonly IReadOnlyCollection<string> _schemas;

        public Database(string name, IReadOnlyCollection<string> schemas)
        {
            this._name = name;
            this._schemas = schemas;
        }

        public string ConnectionString => $"Server={this._name}";

        public string EfProviderPackageName => $"Provider.{this._name}";

        public Task<IReadOnlyCollection<string>> GetSchemasAsync() => Task.FromResult(this._schemas);
    }
}
