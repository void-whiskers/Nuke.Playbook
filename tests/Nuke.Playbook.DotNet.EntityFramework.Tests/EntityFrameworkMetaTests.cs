using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Playbook.DotNet.EntityFramework.Component;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.DotNet.EntityFramework.Tests;

public class EntityFrameworkMetaTests
{
    private static MetaHarness DataRepo() => new MetaHarness().Fixture("Meta/EntityFramework/Data");

    private static MetaHarness DataRepoEditing(Func<string, string> change) =>
        DataRepo().Edit("src/Data/build.toml", change);

    private static EntityFrameworkComponent Component(MetaHarness h) => new(h.FileSystem);

    [Fact]
    public void AnEfTable_BecomesAContextGeneration()
    {
        var h = new MetaHarness().Fixture("Meta/EntityFramework/DataWithDatabase")
            .Edit("src/Data/build.toml", t => t + "modelsNamespace = 'My.Models'\ncontextNamespace = 'My.Context'\npluralise = true\n");
        var sql = new SqlComponent(h.ImageResolver, new SqlEngines());

        var outcome = h.Parse(sql, Component(h)).Single(o => string.Equals(o.Name, "Data", StringComparison.Ordinal));

        outcome.HasErrors.Should().BeFalse();
        var generation = outcome.Only<ContextGeneration>();
        generation.DatabaseName.Should().Be("Db");
        generation.ContextName.Should().Be("MyContext");
        generation.ContextPath.Should().Be("Context");
        generation.ModelsPath.Should().Be("Context/Models");
        generation.Schemas.Should().Equal("demo");
        generation.Framework.Should().Be("net8.0");
        generation.ModelsNamespace.Should().Be("My.Models");
        generation.ContextNamespace.Should().Be("My.Context");
        generation.NoPlural.Should().BeFalse();
        generation.ProjectFile.Should().Be(MetaHarness.Root / "src/Data/Data.csproj");
    }

    [Fact]
    public void ModelsArePluralisedOnlyWhenAskedFor()
    {
        var h = DataRepo();

        h.ParseOne("src/Data", Component(h)).Only<ContextGeneration>().NoPlural.Should().BeTrue();
    }

    [Theory]
    [InlineData("databaseName = 'Db'\n", "'databaseName' is required when using [ef]")]
    [InlineData("contextFolder = 'Context'\n", "'contextFolder' is required when using [ef]")]
    [InlineData("contextName = 'MyContext'\n", "'contextName' is required when using [ef]")]
    [InlineData("schemas = ['demo']\n", "'schemas' is required with at least one value when using [ef]")]
    public void EachRequiredEfSetting_IsReportedWhenMissing(string omitted, string expected)
    {
        var h = DataRepoEditing(t => t.Replace(omitted, string.Empty, StringComparison.Ordinal));

        var outcome = h.ParseOne("src/Data", Component(h));

        outcome.Errors.Should().Equal(expected);
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void ABlankDatabaseName_CountsAsMissing()
    {
        var h = DataRepoEditing(t => t.Replace("databaseName = 'Db'", "databaseName = '  '", StringComparison.Ordinal));

        h.ParseOne("src/Data", Component(h)).Errors.Should().Equal("'databaseName' is required when using [ef]");
    }

    [Fact]
    public void AMissingTargetFramework_IsAnError()
    {
        var h = DataRepoEditing(t => t.Replace("targetFramework = 'net8.0'\n", string.Empty, StringComparison.Ordinal));

        h.ParseOne("src/Data", Component(h)).Errors.Should().Equal("[dotnet]targetFramework is required when using [ef]");
    }

    [Fact]
    public void AMissingProjectFile_IsAnError()
    {
        var h = DataRepo().Without("src/Data/Data.csproj");

        h.ParseOne("src/Data", Component(h)).Errors.Should().Equal("[dotnet] needs a .csproj or .fsproj or .vbproj, could not find next to the meta file. Expected: 'Data.*proj'");
    }

    [Theory]
    [InlineData("[package]\ncontents = 'Assembly'\n\n[dotnet]\ntargetFramework = 'net8.0'\n")]
    [InlineData("[ef]\ndatabaseName = 'Db'\n")]
    public void AMetaFileWithoutBothAnEfAndADotnetTable_IsNotAnEfProject(string toml)
    {
        var h = DataRepo().With("src/Data/build.toml", toml);

        var outcome = h.ParseOne("src/Data", Component(h));

        outcome.Actions.Should().BeEmpty();
        outcome.HasErrors.Should().BeFalse();
    }


    [Fact]
    public async Task AGenerationWhoseDatabaseIsInTheRepository_Validates()
    {
        var h = new MetaHarness().Fixture("Meta/EntityFramework/DataWithDatabase");
        var sql = new SqlComponent(h.ImageResolver, new SqlEngines());

        (await h.ParseAsync(sql, Component(h))).Should().AllSatisfy(o => o.HasErrors.Should().BeFalse());
    }

    [Fact]
    public async Task AGenerationWhoseDatabaseIsNotInTheRepository_IsAnError()
    {
        var h = DataRepo();

        (await h.ParseOneAsync("src/Data", Component(h))).Errors.Should().Equal("EF Context Generation 'Data' cannot find database 'Db' in this repository.");
    }

    private sealed class SqlEngines : ISqlEngineRegistry
    {
        public bool HasEngine(Dialect dialect) => true;

        public IDatabaseEngine GetEngine(Dialect dialect) => throw new NotSupportedException();
    }
}
