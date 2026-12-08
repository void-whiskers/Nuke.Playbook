using System;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

// The sql verification for real, for each dialect: the database image is built with docker (from a repository mocked up from
// an embedded fixture, with grate itself as its base image), a database container is started, the migrations are run against
// it and the schemas are verified. It is the build's logic being tested, not the image. Needs docker - the tests fail without it.
// The builds all use one registry (see DockerRegistryFixture), emptied before each test.
[Collection(EndToEndRuns.Name)]
[RequiresDocker]
public class SqlVerificationEndToEndTests : IClassFixture<DockerRegistryFixture>
{
    private const string BrokenFunction =
        "CREATE FUNCTION demo.\"Broken\"() RETURNS int LANGUAGE plpgsql AS $$ BEGIN RETURN (SELECT \"NoSuchColumn\" FROM demo.\"Thing\" LIMIT 1); END $$;\n";

    private readonly ITestOutputHelper _output;
    private readonly DockerRegistryFixture _registry;

    public SqlVerificationEndToEndTests(ITestOutputHelper output, DockerRegistryFixture registry)
    {
        this._output = output;
        this._registry = registry;
    }

    private E2EFixture Repository(string fixture)
    {
        this._registry.Reset();

        var repository = E2EFixture.OnDisk()
            .Fixture(fixture)
            .WithParameter("FakeDockerAvailable", "true")
            .WithParameter("DockerRegistry", $"{this._registry.Host}/e2e")
            .WithParameter("DockerOrg", "e2e");
        repository.Git.SeedTag("1.0.0");
        repository.Git.SeedTag("component-versions", PackageScenario.ComponentVersions("1.0.0").Replace(PackageScenario.Package, "src/Db", StringComparison.Ordinal));
        repository.Git.ChangedFiles = ["src/Db/up/0.0.0.0/0000-create-table-demo.Thing.sql"];
        repository.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/sql", repository.Root);
        return repository;
    }

    private static string VerificationSummary(E2EFixture repository)
    {
        var results = repository.Root / ".build_temp" / "sql" / "Verification Results";
        var summary = repository.FileSystem.Directory.GetFiles(results, "*.json").Single();
        return repository.FileSystem.File.ReadAllText(summary);
    }

    private void IsMigratedAndItsSchemasVerified<TBuild>(string fixture)
        where TBuild : Playbook, new()
    {
        using var repository = this.Repository(fixture);

        repository.Expecting("DockerBuildBaseImages", "SqlDeploymentVerification", "DockerBuildAppImages", "DockerPublishImages");

        var result = repository.Run<TBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().Be(0, result.Log);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"Passed\"");
    }

    private void AMigrationThatFailsFailsTheBuild<TBuild>(string fixture)
        where TBuild : Playbook, new()
    {
        using var repository = this.Repository(fixture).WithFile("src/Db/up/0.0.0.0/0002-broken.sql", "this is not sql;\n");

        repository.Expecting("DockerBuildBaseImages").ExpectingFailure("SqlDeploymentVerification");

        var result = repository.Run<TBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"MigrationFailed\"");
    }

    [Fact]
    public void PostgresDatabase_IsMigratedAndItsSchemasVerifiedInARealContainer() =>
        this.IsMigratedAndItsSchemasVerified<PostgresBuild>("Sql/PostgresDemo");

    [Fact]
    public void PostgresDatabase_WithAMigrationThatFails_FailsTheBuild() =>
        this.AMigrationThatFailsFailsTheBuild<PostgresBuild>("Sql/PostgresDemo");

    [Fact]
    public void SqlServerDatabase_IsMigratedAndItsSchemasVerifiedInARealContainer() =>
        this.IsMigratedAndItsSchemasVerified<SqlServerBuild>("Sql/SqlServerDemo");

    [Fact]
    public void SqlServerDatabase_WithAMigrationThatFails_FailsTheBuild() =>
        this.AMigrationThatFailsFailsTheBuild<SqlServerBuild>("Sql/SqlServerDemo");

    [Fact]
    public void PostgresDatabase_BuiltOnALocalBaseImage_IsVerifiedBuiltAndPublishedFromIt()
    {
        // publishing builds the application image again, which needs the local base it was built on: without it docker is
        // left with `FROM $base_image` and no image to put there
        using var repository = this.Repository("Sql/PostgresDemo")
            .Edit("src/Db/build.toml", t => t + "localBaseImage = 'grate-base'\n")
            .Edit("src/Db/.dockerfile", t => t.Replace("FROM erikbra/grate:2.1.5", "ARG base_image\nFROM $base_image", StringComparison.Ordinal))
            .WithFile("src/Grate.Base/build.toml", "[package]\ncontents = 'BaseImage'\n\n[docker]\n")
            .WithFile("src/Grate.Base/.dockerfile", "FROM erikbra/grate:2.1.5\n");

        repository.Git.ChangedFiles = [.. repository.Git.ChangedFiles, "src/Grate.Base/.dockerfile"];
        repository.Expecting("DockerBuildBaseImages", "SqlDeploymentVerification", "DockerBuildAppImages", "DockerPublishImages");

        var result = repository.Run<PostgresBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().Be(0, result.Log);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"Passed\"");
    }

    [Fact]
    public void ADatabaseWithNoSchemasToVerify_IsMigratedAndPassesWithoutVerification()
    {
        using var repository = this.Repository("Sql/PostgresDemo").Edit("src/Db/build.toml", t => t.Replace("schemas = ['demo']", "schemas = []", StringComparison.Ordinal));

        repository.Expecting("DockerBuildBaseImages", "SqlDeploymentVerification", "DockerBuildAppImages", "DockerPublishImages");

        var result = repository.Run<PostgresBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().Be(0, result.Log);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"Passed\"").And.Contain("No schemas verified, migrations passed");
    }

    [Fact]
    public void PostgresDatabase_WithAFunctionThatReferencesAColumnThatDoesNotExist_FailsSchemaVerification()
    {
        using var repository = this.Repository("Sql/PostgresDemo").WithFile(
            "src/Db/up/0.0.0.0/0002-create-function-demo.Broken.sql",
            "CREATE FUNCTION demo.\"Broken\"() RETURNS int LANGUAGE plpgsql AS $$ BEGIN RETURN (SELECT \"NoSuchColumn\" FROM demo.\"Thing\" LIMIT 1); END $$;\n");

        repository.Expecting("DockerBuildBaseImages").ExpectingFailure("SqlDeploymentVerification");

        var result = repository.Run<PostgresBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"SchemaValidationFailed\"").And.Contain("Broken");
        result.Log.Should().Contain("failed schema verification");
    }

    [Fact]
    public void SqlServerDatabase_WithAProcedureThatReferencesATableThatDoesNotExist_FailsSchemaVerification()
    {
        using var repository = this.Repository("Sql/SqlServerDemo").WithFile(
            "src/Db/up/0.0.0.0/0002-create-procedure-demo.Broken.sql",
            "CREATE PROCEDURE demo.Broken AS SELECT NoSuchColumn FROM demo.NoSuchTable;\n");

        repository.Expecting("DockerBuildBaseImages").ExpectingFailure("SqlDeploymentVerification");

        var result = repository.Run<SqlServerBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"SchemaValidationFailed\"").And.Contain("Broken");
    }

    [Fact]
    public void PostgresDatabase_WithTheBrokenObjectIgnored_PassesVerification()
    {
        using var repository = this.Repository("Sql/PostgresDemo")
            .Edit("src/Db/build.toml", t => t.Replace("schemas = ['demo']", "schemas = ['demo']\nignored = ['demo.Broken']", StringComparison.Ordinal))
            .WithFile("src/Db/up/0.0.0.0/0002-create-function-demo.Broken.sql", BrokenFunction);

        repository.Expecting("DockerBuildBaseImages", "SqlDeploymentVerification", "DockerBuildAppImages", "DockerPublishImages");

        var result = repository.Run<PostgresBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().Be(0, result.Log);
        VerificationSummary(repository).Should().Contain("\"Outcome\": \"Passed\"");
    }

    [Fact]
    public void PostgresDatabase_WithAnIgnoredObjectNotWrittenAsSchemaDotObject_SkipsItWithAWarning()
    {
        using var repository = this.Repository("Sql/PostgresDemo")
            .Edit("src/Db/build.toml", t => t.Replace("schemas = ['demo']", "schemas = ['demo']\nignored = ['Broken']", StringComparison.Ordinal))
            .WithFile("src/Db/up/0.0.0.0/0002-create-function-demo.Broken.sql", BrokenFunction);

        repository.Expecting("DockerBuildBaseImages").ExpectingFailure("SqlDeploymentVerification");

        var result = repository.Run<PostgresBuild>();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0, "the broken function was not actually ignored");
        result.Log.Should().Contain("is not in the expected format 'schema.object'");
    }
}
