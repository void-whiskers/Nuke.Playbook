using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// A local build runs docker, with no flag, when docker is available, and says so when it is not. The machine's docker is faked
// with the FakeDockerAvailable parameter (see FakeDocker). [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class LocalDockerDetectionEndToEndTests
{
    private const string NotAvailable = "Docker is not available on this machine";

    private readonly ITestOutputHelper _output;

    public LocalDockerDetectionEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static PackageScenario Executable(bool dockerAvailable, params (string Name, string Value)[] parameters)
    {
        var scenario = new PackageScenario(fixture: "PackageKinds/Executable", type: WarGameType.Local);
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/detect", scenario.Fixture.Root);
        scenario.Fixture.WithParameter("FakeDockerAvailable", dockerAvailable ? "true" : "false");
        foreach (var (name, value) in parameters)
        {
            scenario.Fixture.WithParameter(name, value);
        }

        return scenario;
    }

    private E2EResult Run(PackageScenario scenario)
    {
        var result = scenario.Run<LocalDotNetBuild>();
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public void WithDockerAvailable_BuildsTheImage()
    {
        using var scenario = Executable(true, ("DockerRegistry", "ghcr.io/acme"), ("DockerOrg", "acme"));
        scenario.Expecting("DockerBuildAppImages").ExpectingWork("docker: build and load");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Docker.BuiltAndLoaded.Should().ContainSingle();
        scenario.Docker.PushedLoaded.Should().BeEmpty("detecting docker turns on building images, never pushing them");
        scenario.Docker.BuiltForPush.Should().BeEmpty("an image that is not going to be pushed is not built the way a pushed one is");
        result.Log.Should().NotContain(NotAvailable);
    }

    [Fact]
    public void WithDockerAvailableAndNoRegistry_FailsAndSaysWhyItNeedsOne()
    {
        using var scenario = Executable(true, ("DockerOrg", "acme"));
        scenario.ExpectingFailure("CoreBoot");

        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Docker Registry is required").And.Contain("Docker was found on this machine");
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
    }

    [Fact]
    public void WithDockerNotAvailable_WarnsAndSkipsTheImageWithoutNeedingARegistry()
    {
        using var scenario = Executable(false);
        scenario.Expecting("DotNetPublish");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain(NotAvailable);
        result.Targets["DockerBuildAppImages"].Should().Be("Skipped");
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
    }

    [Fact]
    public void WithDockerNotAvailableAndLocalDockerPushSet_WarnsAndPushesNothing()
    {
        using var scenario = Executable(false, ("LocalDockerPush", "true"), ("DockerRegistry", "ghcr.io/acme"), ("DockerOrg", "acme"));
        scenario.Expecting("DotNetPublish");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain(NotAvailable);
        result.Targets["DockerPublishImages"].Should().Be("Skipped");
        scenario.Docker.PushedLoaded.Should().BeEmpty();
    }

    [Fact]
    public void OnABuildServerWithoutDocker_FailsWhereDockerIsNeededAndSaysSo()
    {
        using var scenario = new PackageScenario(fixture: "PackageKinds/Executable");
        scenario.PushBuild("feat/detect").ExpectingFailure("DockerLogin");
        scenario.Fixture.WithParameter("FakeDockerAvailable", "false");

        var result = scenario.Run();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Docker is required to build and publish images on a build server");
        scenario.Docker.BuiltAndLoaded.Should().BeEmpty();
        scenario.Docker.PushedLoaded.Should().BeEmpty();
    }

    [Fact]
    public void OnABuildServerWithoutDocker_AndNoImages_Passes()
    {
        using var scenario = new PackageScenario();
        scenario.PushBuild("feat/detect").Expecting("DotNetCompile");
        scenario.Fixture.WithParameter("FakeDockerAvailable", "false");

        var result = scenario.Run();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().NotContain("Docker is required");
    }
}
