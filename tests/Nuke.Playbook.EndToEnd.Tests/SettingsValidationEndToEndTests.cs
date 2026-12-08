using System;
using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// What a build says when a plugin is switched on without its settings (docker found without a registry, and so on), and the other
// side of the same switches: a local build without the --local* flag must not build images, push packages or touch Octopus.
// These run as local builds (a build server's needs no flag, and is checked at the end).
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class SettingsValidationEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public SettingsValidationEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static PackageScenario Scenario(string fixture = "PackageKinds/Library", Action<E2EFixture>? arrange = null, WarGameType type = WarGameType.Local)
    {
        var scenario = new PackageScenario(fixture: fixture, type: type);
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/settings", scenario.Fixture.Root);
        arrange?.Invoke(scenario.Fixture);
        return scenario;
    }

    private static PackageScenario OctopusScenario(Action<E2EFixture>? arrange = null, WarGameType type = WarGameType.Local)
    {
        var scenario = Scenario(arrange: arrange, type: type);
        scenario.Fixture.Edit("src/Lib/build.toml", t => t.Replace("'Library'\n", "'Library'\ndeploymentPackage = true\n", StringComparison.Ordinal) + "\n[octopus]\nprojects = ['web']\n");
        scenario.Octopus.WithProject("Default", "web", ("Lib.Deployment", "Deploy", "Lib.Deployment"));
        return scenario;
    }

    private E2EResult Run<TBuild>(PackageScenario scenario)
        where TBuild : Playbook, new()
    {
        var result = scenario.Run<TBuild>();
        this._output.WriteLine(result.Log);
        return result;
    }

    [Theory]
    [InlineData("FakeDockerAvailable")]
    [InlineData("LocalDockerPush")]
    public void Docker_SwitchedOnWithoutARegistry_FailsTheBuildAndSaysWhatIsMissing(string flag)
    {
        using var scenario = Scenario("PackageKinds/Executable", f => f.WithParameter(flag, "true").WithParameter("DockerOrg", "acme"));

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<LocalDotNetBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Docker Registry is required when running in CI or with --localDockerPush");
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
    }

    [Fact]
    public void Docker_ARegistryInTheEnvironmentOfTheTestRun_IsNotSeenByABuildThatLeavesItOut()
    {
        // a CI job exports its own settings as NUKE_ variables, and Nuke fills a parameter from them: a build in a test
        // must only see the parameters the test gave it
        const string Variable = "NUKE_DOCKERREGISTRY";
        var original = System.Environment.GetEnvironmentVariable(Variable);
        System.Environment.SetEnvironmentVariable(Variable, "ghcr.io/from-the-environment");

        try
        {
            using var scenario = Scenario("PackageKinds/Executable", f => f.WithParameter("FakeDockerAvailable", "true").WithParameter("DockerOrg", "acme"));

            scenario.ExpectingFailure("CoreBoot");
            var result = this.Run<LocalDotNetBuild>(scenario);

            result.ExitCode.Should().NotBe(0);
            result.Log.Should().Contain("Docker Registry is required");
            System.Environment.GetEnvironmentVariable(Variable).Should().Be("ghcr.io/from-the-environment", "the run puts back what it took away");
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(Variable, original);
        }
    }

    [Fact]
    public void Docker_SwitchedOnWithoutAnOrg_FailsTheBuildAndSaysWhatIsMissing()
    {
        using var scenario = Scenario("PackageKinds/Executable", f => f.WithParameter("FakeDockerAvailable", "true").WithParameter("DockerRegistry", "ghcr.io/acme"));

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<LocalDotNetBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Docker Org is required when running in CI or with --localDockerPush");
    }

    [Fact]
    public void Docker_ALocalBuildWithoutTheFlag_BuildsNoImagesForAPackageThatHasNone()
    {
        using var scenario = Scenario();

        scenario.Expecting("DotNetCompile", "DotNetNugetPack");
        var result = this.Run<LocalDotNetBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
        scenario.Docker.BuiltAndPushed.Should().BeEmpty();
        scenario.Docker.Pushed.Should().BeEmpty();
    }

    [Fact]
    public void Docker_AnExecutableBuiltLocallyWithoutTheFlag_IsPlannedWithoutDockerAndBuildsNoImage()
    {
        using var scenario = Scenario("PackageKinds/Executable");

        scenario.Expecting("DotNetPublish");
        var result = this.Run<LocalDotNetBuild>(scenario);

        // the image is planned, which names it, but nothing reads a name that needs the docker settings until a docker target runs
        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().NotContain("Docker Setup has not been performed");
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
        scenario.Docker.BuiltAndPushed.Should().BeEmpty();
    }

    [Fact]
    public void Octopus_SwitchedOnWithoutAToken_FailsTheBuildAndSaysWhatIsMissing()
    {
        using var scenario = OctopusScenario(f => f.WithParameter("LocalOctopus", "true").WithParameter("OctopusUrl", "https://octopus.example"));

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<LocalOctopusBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Octopus Token is required when running in CI or with --localOctopus");
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
    }

    [Fact]
    public void Octopus_SwitchedOnWithoutAUrl_FailsTheBuildAndSaysWhatIsMissing()
    {
        using var scenario = OctopusScenario(f => f.WithParameter("LocalOctopus", "true").WithParameter("OctopusToken", "API-KEY"));

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<LocalOctopusBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Octopus Url is required when running in CI or with --localOctopus");
    }

    [Fact]
    public void Octopus_ALocalBuildWithoutTheFlag_TouchesNothingInOctopus()
    {
        using var scenario = OctopusScenario();
        // a project the server does not have: were the meta file validated against the server, as it is when Octopus is in use, the build would fail
        scenario.Fixture.Edit("src/Lib/build.toml", t => t.Replace("['web']", "['nowhere']", StringComparison.Ordinal));

        scenario.Expecting("PaketPack", "DotNetNugetPack");
        var result = this.Run<LocalOctopusBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.BuildInformation.Should().BeEmpty();
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
    }

    [Fact]
    public void Nuget_ALocalBuildWithoutTheFlag_PushesNothing()
    {
        using var scenario = Scenario(arrange: f => f.WithParameter("NugetFeed", "https://feed.example/v3/index.json").WithParameter("NugetToken", "secret"));

        scenario.Expecting("DotNetNugetPack");
        var result = this.Run<LocalDotNetBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.NugetPush.Pushes.Should().BeEmpty();
    }

    [Fact]
    public void Nuget_ALocalBuildWithTheFlag_PushesThePackageToTheFeedWithTheToken()
    {
        using var scenario = Scenario(arrange: f => f.WithParameter("LocalNugetPush", "true").WithParameter("NugetFeed", "https://feed.example/v3/index.json").WithParameter("NugetToken", "secret"));

        scenario.Expecting("DotNetNugetPush").ExpectingWork("nuget push: to https://feed.example/v3/index.json");
        var result = this.Run<LocalDotNetBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (_, feed, token) = scenario.NugetPush.Pushes.Should().ContainSingle().Which;
        feed.Should().Be("https://feed.example/v3/index.json");
        token.Should().Be("secret");
    }

    // ---- the same switches on a build server, which needs none of the flags but must be given the settings ----------------------------

    [Fact]
    public void Docker_ABuildServerWithoutARegistry_FailsTheBuildAndSaysWhatIsMissing()
    {
        using var scenario = Scenario("PackageKinds/Executable", f => f.WithoutParameter("DockerRegistry"), WarGameType.Server);

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<DotNetBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Docker Registry is required when running in CI or with --localDockerPush");
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
    }

    [Fact]
    public void Docker_ABuildServerWithoutAnOrg_FailsTheBuildAndSaysWhatIsMissing()
    {
        using var scenario = Scenario("PackageKinds/Executable", f => f.WithoutParameter("DockerOrg"), WarGameType.Server);

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<DotNetBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Docker Org is required when running in CI or with --localDockerPush");
    }

    [Fact]
    public void Octopus_ABuildServerWithoutAToken_FailsTheBuildAndSaysWhatIsMissing()
    {
        using var scenario = OctopusScenario(f => f.WithParameter("OctopusUrl", "https://octopus.example"), WarGameType.Server);

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run<OctopusBuild>(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Octopus Token is required when running in CI or with --localOctopus");
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
    }

    [Fact]
    public void Octopus_ABuildServerWithItsSettings_CreatesTheReleaseWithoutTheFlag()
    {
        using var scenario = OctopusScenario(f => f.WithParameter("OctopusUrl", "https://octopus.example").WithParameter("OctopusToken", "API-KEY"), WarGameType.Server);
        scenario.PushBuild("feat/settings").ExpectingWork("octopus: create release");

        var result = this.Run<OctopusBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.CreatedReleases.Should().NotBeEmpty();
    }

    [Fact]
    public void Nuget_ABuildServerWithAFeed_PushesThePackageToItWithTheTokenWithoutTheFlag()
    {
        using var scenario = Scenario(
            arrange: f => f.WithParameter("NugetFeed", "https://feed.example/v3/index.json").WithParameter("NugetToken", "secret"),
            type: WarGameType.Server);
        scenario.PushBuild("feat/settings").Expecting("DotNetNugetPush");

        var result = this.Run<DotNetBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (_, feed, token) = scenario.NugetPush.Pushes.Should().ContainSingle().Which;
        feed.Should().Be("https://feed.example/v3/index.json");
        token.Should().Be("secret");
    }

    [Fact]
    public void Docker_ABuildServer_BuildsAnExecutablesImageWithoutTheFlag()
    {
        using var scenario = Scenario("PackageKinds/Executable", type: WarGameType.Server);
        scenario.PushBuild("feat/settings").Expecting("DockerBuildAppImages").ExpectingWork("docker: build and load");

        var result = this.Run<DotNetBuild>(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Docker.BuiltAndLoaded.Should().ContainSingle();
    }

    [Fact]
    public void Docker_TheVersioningPullRequest_DoesNotLogIn_ButTheCandidateBuildDoes()
    {
        using var scenario = Scenario("PackageKinds/Executable", type: WarGameType.Server);
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DockerLogin", "DockerBuildAppImages");
        this.Run<DotNetBuild>(scenario).ExitCode.Should().Be(0);
        var loginsAfterTheCandidate = scenario.Docker.Logins.Count;

        scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks");
        var versioningPullRequest = this.Run<DotNetBuild>(scenario);

        versioningPullRequest.ExitCode.Should().Be(0, versioningPullRequest.Log);
        loginsAfterTheCandidate.Should().BeGreaterThan(0, "a candidate build works in docker");
        scenario.Docker.Logins.Count.Should().Be(loginsAfterTheCandidate, "the versioning pull request only records a version, so it has no docker work to log in for");
        versioningPullRequest.StatusOf("DockerLogin").Should().NotBe("Succeeded");
    }
}
