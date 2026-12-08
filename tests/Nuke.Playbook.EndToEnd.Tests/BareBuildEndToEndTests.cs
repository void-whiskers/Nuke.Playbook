using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// Whole Nuke builds executed in-process against an isolated directory (see E2EFixture).
// Builds share IBase's process-wide static container, so every end-to-end class is in the one collection and they run one at a time.
[Collection(EndToEndRuns.Name)]
public partial class BareBuildEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public BareBuildEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    // every build's log and target table go to the test output, so a run can be read even when it passes
    private E2EResult Run(E2EFixture fixture)
    {
        fixture.Output = this._output;
        var result = fixture.Run<BareTestBuild>();
        this._output.WriteLine(result.Log);
        return result;
    }

    private E2EResult Run(PackageScenario scenario)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run();
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public void Run_OnDiskWithNoMetaFiles_BootsThroughTheFakesThenFailsSetup()
    {
        using var fixture = E2EFixture.OnDisk();

        fixture.ExpectingFailure("CoreBoot");
        var result = this.Run(fixture);

        result.ExitCode.Should().NotBe(0, result.Log);
        result.Log.Should().Contain("No meta files parsed");
        // the fake git client saw the base branch fetch - nothing touched the real repository
        fixture.Git.FetchCalls.Should().Contain("main");
    }

    [Fact]
    public void Run_InMemoryWithAMetaFile_FindsItThenFindsNoPluginToHandleIt()
    {
        using var fixture = E2EFixture.InMemory().Fixture("Bare/MetaOnly");

        fixture.ExpectingFailure("CoreBoot");
        var result = this.Run(fixture);

        // the meta file lives only in the MockFileSystem, so finding it proves the build reads through IFileSystem
        result.Log.Should().Contain("1 valid meta files");
        result.Log.Should().Contain("No build actions produced by any meta files");
    }

    [Fact]
    public void Run_WhenTheTestHostWasStartedWithAnArgument_DoesNotLookForItAsATarget()
    {
        // Rider's test runner starts the host with a "connect" argument, and Nuke reads the command line of the process for the targets to run
        TestBuildRunner.GiveNukeTheseArguments(["connect"]);
        using var fixture = E2EFixture.InMemory().Fixture("Bare/MetaOnly");

        fixture.ExpectingFailure("CoreBoot");
        var result = this.Run(fixture);

        result.Log.Should().NotContain("Target with name");
        result.Log.Should().Contain("1 valid meta files");
    }

    [Fact]
    public void Run_AfterABuildThatFailed_DoesNotReportItsErrors()
    {
        using (var failing = E2EFixture.OnDisk())
        {
            failing.ExpectingFailure("CoreBoot");
            this.Run(failing).ExitCode.Should().NotBe(0);
        }

        using var scenario = new PackageScenario();
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/widget", scenario.Fixture.Root);
        scenario.Fixture.Environment.KeepFilesOnDisk = true;
        scenario.Expecting("DotNetCompile", "DotNetNugetPack");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().NotContain("has thrown an exception", "that was the previous build's error, not this one's");
    }

    [Fact]
    public void Run_ASuccessfulBuild_EndsWithTheFinalMessage()
    {
        using var scenario = new PackageScenario();
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/widget", scenario.Fixture.Root);
        scenario.Fixture.Environment.KeepFilesOnDisk = true;

        scenario.Expecting("DotNetCompile", "DotNetNugetPack");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().Contain("Hooray it passed!!");
        result.Log.Should().NotContain("never set an output");
    }

    [Fact]
    public void Run_AFailedBuild_EndsWithTheFinalMessage()
    {
        using var fixture = E2EFixture.OnDisk();

        fixture.ExpectingFailure("CoreBoot");
        var result = this.Run(fixture);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Oh no, that didn't work!!");
        result.Log.Should().NotContain("never set an output");
    }

    private sealed partial class BareTestBuild() : Wargame(WarGameType.Server)
    { }
}
