using System;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.EndToEnd.Harness.Fakes;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// A database package, planned: its image is built (with docker faked) and its schemas are queued for verification.
// These runs turn the verification off with the NoVerify parameter - it starts real containers, which
// SqlVerificationEndToEndTests does. [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class SqlPackageEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public SqlPackageEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static E2EFixture Repository()
    {
        var fixture = E2EFixture.OnDisk()
            .Fixture("Sql/Database")
            .WithParameter("FakeDockerAvailable", "true")
            .WithParameter("DockerRegistry", "ghcr.io/acme")
            .WithParameter("DockerOrg", "acme")
            .WithParameter("NoVerify", "true");
        fixture.Git.SeedTag("1.0.0");
        fixture.Git.SeedTag("component-versions", PackageScenario.ComponentVersions("1.0.0").Replace(PackageScenario.Package, "src/Db", StringComparison.Ordinal));
        fixture.Git.ChangedFiles = ["src/Db/runAfterCreateDatabase/001.sql"];
        fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/sql", fixture.Root);
        return fixture;
    }

    [Fact]
    public void Database_HasItsImageBuiltAndItsSchemasQueuedForVerification()
    {
        using var fixture = Repository();
        var docker = new FakeDockerCli();

        var result = fixture.ExpectingWork("docker: build and load").Run<SqlServerBuild>((container, _) => container.RegisterInstance<IDockerCli>(docker));
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("GrateDatabaseVerification");
        result.Log.Should().Contain("src/Db @ 1.0.0 => 1.1.0-sql");
        docker.BuiltAndLoaded.Should().ContainSingle();
        result.Log.Should().Contain("SqlDeploymentVerification").And.Contain("Skipped");
    }

    [Fact]
    public void Database_WithoutAnEngineForItsDialect_IsRejected()
    {
        using var fixture = Repository();

        fixture.ExpectingFailure("CoreBoot");
        var result = fixture.Run<SqlWithoutEngineBuild>((container, _) => container.RegisterInstance<IDockerCli>(new FakeDockerCli()));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("dialect 'MsSql' does not have an engine registered");
    }

    [Fact]
    public void Database_WithoutADialect_IsRejected()
    {
        using var fixture = Repository().Edit("src/Db/build.toml", t => t.Replace("dialect = 'MsSql'\n", string.Empty, StringComparison.Ordinal));

        fixture.ExpectingFailure("CoreBoot");
        var result = fixture.Run<SqlServerBuild>((container, _) => container.RegisterInstance<IDockerCli>(new FakeDockerCli()));

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("[sql] dialect is required");
    }
}
