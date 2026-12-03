using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Playbook.DotNet.EntityFramework.Cli;
using Nuke.Playbook.DotNet.EntityFramework.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.DotNet.EntityFramework.Tests.Cli;

// Contract tests: EntityFrameworkCli runs the real `dotnet ef dbcontext scaffold` against a real Postgres (a docker container) and a real
// project, and what it writes is read back. Each test scaffolds into its own folders of the shared project.
public sealed class EntityFrameworkCliTests : IClassFixture<ScaffoldFixture>
{
    private readonly EntityFrameworkCli _cli = new();
    private readonly ScaffoldFixture _fixture;

    public EntityFrameworkCliTests(ScaffoldFixture fixture)
    {
        this._fixture = fixture;
    }

    private ScaffoldRequest Request(string name, string[]? schemas = null, bool noPluralize = false, string? modelsNamespace = null, string? connection = null) =>
        this.Request(this._fixture.NewProject(name), name, schemas, noPluralize, modelsNamespace, connection);

    private ScaffoldRequest Request(AbsolutePath project, string name, string[]? schemas, bool noPluralize, string? modelsNamespace, string? connection) =>
        new()
        {
            Connection = connection ?? this._fixture.Connection(),
            Provider = ScaffoldFixture.Provider,
            Configuration = null,
            NoPluralize = noPluralize,
            ContextName = $"{name}Context",
            Schemas = schemas ?? ["public"],
            ContextNamespace = $"Demo.{name}.Data",
            ModelsPath = (AbsolutePath)Path.Combine(project.Parent, "Models"),
            ContextPath = (AbsolutePath)Path.Combine(project.Parent, "Data"),
            Project = project,
            ModelsNamespace = modelsNamespace,
        };

    private static string[] Files(AbsolutePath folder) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*.cs").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray() : [];


    [Theory]
    [InlineData("Host=localhost;Port=5432;Database=Db;Username=postgres;Password=s3cret!", "s3cret!")]
    [InlineData("Server=localhost,1433;Database=Db;User Id=sa;Password=s3cret!;TrustServerCertificate=True", "s3cret!")]
    [InlineData("Server=localhost;Database=Db;User Id=sa;Pwd=s3cret!", "s3cret!")]
    public void Redact_TakesThePasswordOutOfAConnectionString_AndKeepsTheRest(string connection, string password)
    {
        var redacted = EntityFrameworkCli.Redact(connection);

        redacted.Should().NotContain(password).And.Contain("***").And.Contain("localhost").And.ContainEquivalentOf("database=Db");
    }
    [Fact]
    public void Scaffold_WritesAnEntityPerTableAndTheContext()
    {
        var request = this.Request("Basic");

        this._cli.Scaffold(request);

        Files(request.ModelsPath).Should().Equal("thing.cs");
        Files(request.ContextPath).Should().Equal("BasicContext.cs");
        System.IO.File.ReadAllText(request.ContextPath / "BasicContext.cs").Should().Contain("namespace Demo.Basic.Data;");
    }

    [Fact]
    public void Scaffold_WithNoPluralize_KeepsTheTableNameAsItIs()
    {
        var request = this.Request("Plain", noPluralize: true);

        this._cli.Scaffold(request);

        Files(request.ModelsPath).Should().Equal("things.cs");
    }

    [Fact]
    public void Scaffold_OnlyReadsTheSchemasAskedFor()
    {
        var request = this.Request("Other", schemas: ["other"]);

        this._cli.Scaffold(request);

        Files(request.ModelsPath).Should().Equal("stuff.cs");
    }

    [Fact]
    public void Scaffold_WithAModelsNamespace_PutsTheEntitiesInIt()
    {
        var request = this.Request("Namespaced", modelsNamespace: "Demo.Entities");

        this._cli.Scaffold(request);

        System.IO.File.ReadAllText(request.ModelsPath / "thing.cs").Should().Contain("namespace Demo.Entities;");
    }

    [Fact]
    public void Scaffold_UsesTheDatabaseNamesForTheEntities()
    {
        var request = this.Request("Names");

        this._cli.Scaffold(request);

        System.IO.File.ReadAllText(request.ModelsPath / "thing.cs").Should().Contain("public partial class thing");
    }

    [Fact]
    public void Scaffold_AgainOverTheSameFiles_ReplacesThem()
    {
        var request = this.Request("Again");
        this._cli.Scaffold(request);
        System.IO.File.AppendAllText(request.ModelsPath / "thing.cs", "\n// edited by hand\n");

        this._cli.Scaffold(request);

        System.IO.File.ReadAllText(request.ModelsPath / "thing.cs").Should().NotContain("edited by hand", "a scaffold is regenerated, never merged");
    }

    [Fact]
    public void Scaffold_WhenTheDatabaseCannotBeReached_Fails()
    {
        var request = this.Request("Unreachable", connection: ScaffoldFixture.UnreachableConnection);

        var scaffold = () => this._cli.Scaffold(request);

        scaffold.Should().Throw<ProcessException>();
        Files(request.ModelsPath).Should().BeEmpty();
    }
}
