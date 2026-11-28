using System;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// One package of each dotnet kind, built on a feature branch, asserting on what the faked dotnet CLI was asked
// to do. Each starts from the library fixture (or the executable one) and changes what makes it that kind.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class PackageKindsEndToEndTests
{
    private const string ProjectFile = "src/Lib/Lib.csproj";

    private readonly ITestOutputHelper _output;

    public PackageKindsEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static Func<string, string> ContentsAre(string contents) => t => t.Replace("'Library'", $"'{contents}'", StringComparison.Ordinal);

    private static Func<string, string> WithPaket() => t => t + "\n[paket]\n";

    private static PackageScenario Scenario(Action<E2EFixture>? arrange = null, string fixture = "PackageKinds/Library", WarGameType type = WarGameType.Server)
    {
        var scenario = new PackageScenario(fixture: fixture, type: type);
        scenario.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn("feat/kinds", scenario.Fixture.Root);
        arrange?.Invoke(scenario.Fixture);
        return scenario;
    }

    private E2EResult Build(PackageScenario scenario)
    {
        var result = scenario.Run();
        this._output.WriteLine(result.Log);
        result.ExitCode.Should().Be(0, result.Log);
        return result;
    }

    [Fact]
    public void Library_IsCompiledAndPackedWithDotnetPack()
    {
        using var scenario = Scenario();
        scenario.Expecting("DotNetRestore", "DotNetFormat", "DotNetCompile", "DotNetNugetPack").ExpectingWork("dotnet: pack Lib.csproj");

        this.Build(scenario);

        scenario.DotNet.Builds.Should().NotBeEmpty();
        scenario.DotNet.Packs.Should().ContainSingle().Which.Should().Be(scenario.Fixture.Root / ProjectFile);
        scenario.DotNet.Publishes.Should().BeEmpty();
    }

    [Fact]
    public void Library_HasItsFormattingAndStyleVerifiedBeforeItIsCompiled()
    {
        using var scenario = Scenario();
        scenario.Expecting("DotNetFormat", "DotNetCompile").ExpectingWork("dotnet: format build.sln (verify only)");

        this.Build(scenario);

        scenario.DotNet.Formats.Should().ContainSingle().Which.VerifyOnly.Should().BeTrue("a build checks the rules, it does not rewrite files");
        scenario.DotNet.Builds.Should().NotBeEmpty();
    }

    [Fact]
    public void Library_IsRestoredOnce_BeforeItIsFormattedAndCompiled()
    {
        using var scenario = Scenario();
        scenario.Expecting("DotNetRestore", "DotNetFormat", "DotNetCompile").ExpectingWork("dotnet: restore", "dotnet: format");

        this.Build(scenario);

        var calls = scenario.DotNet.Calls;
        calls.Count(call => string.Equals(call, "restore", StringComparison.Ordinal)).Should().Be(1, "the formatter runs without restoring, and the compile step needs no second restore");
        calls.ToList().IndexOf("restore").Should().BeLessThan(calls.ToList().IndexOf("format"), "the style rules need the restored projects");
        calls.ToList().IndexOf("format").Should().BeLessThan(calls.ToList().IndexOf("build"));
    }

    [Fact]
    public void Library_WhoseCodeDoesNotConform_FailsTheBuildBeforeCompiling()
    {
        using var scenario = Scenario();
        scenario.DotNet.CodeConforms = false;

        scenario.Expecting("DotNetRestore").ExpectingFailure("DotNetFormat");
        var result = scenario.Run();
        this._output.WriteLine(result.Log);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("formatting and style rules").And.Contain("--LintFix");
        scenario.DotNet.Builds.Should().BeEmpty("lint runs before compile");
    }

    [Fact]
    public void Library_WithAPaketTable_IsPackedWithPaketInsteadOfDotnetPack()
    {
        using var scenario = Scenario(f => f.Edit("src/Lib/build.toml", WithPaket()));
        scenario.Expecting("PaketPrepareTemplateFiles", "PaketPack").ExpectingWork("paket: pack");

        this.Build(scenario);

        scenario.Paket.Packs.Should().ContainSingle();
        scenario.DotNet.Packs.Should().BeEmpty();
    }

    [Fact]
    public void Analyser_WithAPaketTable_IsRejectedBecausePaketCannotPackOne()
    {
        using var scenario = Scenario(f => f.Edit("src/Lib/build.toml", t => WithPaket()(ContentsAre("Analyser")(t))));

        scenario.ExpectingFailure("CoreBoot");
        var result = scenario.Run();

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("[paket] is not valid when contents are 'analyser'");
    }

    [Theory]
    [InlineData("Analyser")]
    [InlineData("CliTool")]
    public void AnalysersAndCliTools_AreAlwaysPackedWithDotnetPack(string contents)
    {
        using var scenario = Scenario(f => f.Edit("src/Lib/build.toml", ContentsAre(contents)));

        scenario.Expecting("DotNetNugetPack", "DotNetNugetPush");

        this.Build(scenario);

        scenario.DotNet.Packs.Should().ContainSingle().Which.Should().Be(scenario.Fixture.Root / ProjectFile);
    }

    [Fact]
    public void Analyser_IsBuiltOnItsOwnBeforeTheFormatterLoadsTheSolution()
    {
        using var scenario = Scenario(f => f.Edit("src/Lib/build.toml", ContentsAre("Analyser")));
        scenario.Expecting("DotNetBuildAnalysers", "DotNetFormat", "DotNetCompile");

        var result = this.Build(scenario);

        var order = result.Targets.Keys.ToList();
        order.IndexOf("DotNetBuildAnalysers").Should().BeLessThan(order.IndexOf("DotNetFormat"));
        scenario.DotNet.Builds.First().Should().Be(scenario.Fixture.Root / ProjectFile, "the analyser project is built by itself first, then everything is compiled with the solution");
        scenario.DotNet.Builds.Should().HaveCountGreaterThan(1);
    }

    [Fact]
    public void ALibrary_HasNoAnalyserToBuildBeforeTheFormatter()
    {
        using var scenario = Scenario();
        scenario.Expecting("DotNetFormat");

        var result = this.Build(scenario);

        result.StatusOf("DotNetBuildAnalysers").Should().Be("Skipped");
        scenario.DotNet.Builds.Should().OnlyContain(b => b.ToString().EndsWith(".sln", StringComparison.Ordinal), "only the solution is built, in the compile step");
    }

    [Fact]
    public void Assembly_IsCompiledAndVersionedButNeverPacked()
    {
        using var scenario = Scenario(f => f.Edit("src/Lib/build.toml", ContentsAre("Assembly")));

        scenario.Expecting("DotNetCompile");

        var result = this.Build(scenario);

        scenario.DotNet.Builds.Should().NotBeEmpty();
        scenario.DotNet.Packs.Should().BeEmpty();
        result.Log.Should().Contain("src/Lib @ 1.0.0 => 1.1.0-kinds");
    }

    [Fact]
    public void Executable_WithDockerAvailable_IsPublishedAndBuiltAsAnApplicationImageButNeitherPackedNorPushed()
    {
        using var scenario = Scenario(
            f => f.WithParameter("FakeDockerAvailable", "true").WithParameter("DockerRegistry", "ghcr.io/acme").WithParameter("DockerOrg", "acme"),
            fixture: "PackageKinds/Executable",
            type: WarGameType.Local);
        scenario.Expecting("DotNetPublish", "DockerBuildAppImages").ExpectingWork("dotnet: publish", "docker: build and load");

        this.Build(scenario);

        // an executable is always shipped as a docker application image: it needs a [docker] table and one dockerfile,
        // and docker has to be available (found on the machine locally) for the image to be built
        scenario.DotNet.Publishes.Should().ContainSingle().Which.Should().Be(scenario.Fixture.Root / ProjectFile);
        scenario.DotNet.Packs.Should().BeEmpty();
        scenario.Docker.BuiltAndLoaded.Should().ContainSingle();
        scenario.Docker.BuiltAndPushed.Should().BeEmpty();
        scenario.Docker.Pushed.Should().BeEmpty();
    }

    [Fact]
    public void Executable_OnABuildServer_IsBuiltAndPushedAsAnApplicationImage()
    {
        using var scenario = Scenario(fixture: "PackageKinds/Executable");
        scenario.PushBuild("feat/kinds").Expecting("DotNetPublish", "DockerBuildAppImages", "DockerPublishImages").ExpectingWork("dotnet: publish", "docker: build and push");

        this.Build(scenario);

        scenario.DotNet.Publishes.Should().ContainSingle().Which.Should().Be(scenario.Fixture.Root / ProjectFile);
        scenario.DotNet.Packs.Should().BeEmpty();
        scenario.Docker.BuiltAndLoaded.Should().ContainSingle();
        scenario.Docker.BuiltAndPushed.Should().ContainSingle("a build server publishes the image it built, with no flag");
    }

    [Fact]
    public void AMetaFileNoPluginRecognises_FailsTheBuildAndNamesIt()
    {
        // a typo in contents beside a [docker] table, which several plugins read: none of them can say it is wrong
        using var scenario = Scenario(f => f.WithFile("src/Typo/build.toml", "[package]\ncontents = 'Libary'\n\n[docker]\n"));

        scenario.ExpectingFailure("CoreBoot");
        var result = scenario.Run();

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Build Item with Errors: Typo");
        result.Log.Should().Contain("Nothing in this build recognised this meta file (tables: [package], [docker]; package contents: 'Libary')");
    }

    [Fact]
    public void UnitTest_IsRunButNeverVersionedOrPacked()
    {
        using var scenario = Scenario(f => f.Edit("src/Lib/build.toml", ContentsAre("UnitTest")));

        scenario.Expecting("DotNetCompile", "DotNetUnitTest");

        this.Build(scenario);

        scenario.DotNet.Tests.Should().NotBeEmpty();
        scenario.DotNet.Packs.Should().BeEmpty();
    }
}
