using System;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Template;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests;

public class DotnetMetaTests
{
    private static DotnetComponent Component(MetaHarness h) => new(
        new DotNetSettings
        {
            Configuration = "Release",
            DotnetTempDirectory = MetaHarness.Root / ".build_temp" / "dotnet",
            NuGetPackageDirectory = MetaHarness.Root / "packages",
            NuGetPromoteDirectory = MetaHarness.Root / "promote",
        },
        new NoSolutionState(),
        h.ImageResolver,
        h.FileSystem,
        new FakeBuildEnvironment { RootDirectory = MetaHarness.Root });

    private static MetaHarness Library() => new MetaHarness().Fixture("Meta/Dotnet/Library");

    private static MetaHarness LibraryAs(string contents) =>
        Library().Edit("src/Lib/build.toml", t => t.Replace("'Library'", $"'{contents}'", StringComparison.Ordinal));

    private static AbsolutePath Csproj(string folder = "src/Lib") => MetaHarness.Root / folder / $"{folder.Split('/').Last()}.csproj";

    [Fact]
    public void Library_IsCompiledVersionedAndPackedWithDotnetPack()
    {
        var h = Library();

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.HasErrors.Should().BeFalse();
        outcome.Only<DotnetCompilation>().Should().Match<DotnetCompilation>(c => c.Versioned && c.ProjectFile == Csproj());
        var pack = outcome.Only<DotnetPack>();
        pack.Name.Should().Be("Lib");
        pack.ProjectFile.Should().Be(Csproj());
        pack.Should().NotBeOfType<DotnetTool>();
        outcome.Of<PaketFile>().Should().BeEmpty();
    }

    [Fact]
    public void Library_WithAPaketTable_IsPackedWithPaketInsteadOfDotnetPack()
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/LibraryWithPaket");

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.Of<DotnetPack>().Should().BeEmpty();
        outcome.Only<DotnetCompilation>().Versioned.Should().BeTrue();
        var template = outcome.Only<PaketFile>();
        template.TemplateType.Should().Be(TemplateType.Project);
        template.Dependencies.Should().Equal("Nuke.Playbook.Generators");
        template.Files.Should().Equal("x ==> y");
        template.Options.Should().Equal("--no-restore");
        outcome.Only<PaketPackage>().Name.Should().Be("Lib");
    }

    [Theory]
    [InlineData("Library")]
    [InlineData("Assembly")]
    [InlineData("CliTool")]
    [InlineData("Analyser")]
    [InlineData("UnitTest")]
    public void APackageWithoutAProjectFileNextToItsMetaFile_IsAnError(string contents)
    {
        var h = LibraryAs(contents).Without("src/Lib/Lib.csproj");

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.Errors.Should().Equal("[dotnet] needs .csproj or .fsproj or .vbproj, could not find next to the meta file. Expected: 'Lib.*proj'");
        outcome.Actions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("csproj")]
    [InlineData("fsproj")]
    [InlineData("vbproj")]
    public void AnyKindOfProjectFile_IsFound(string extension)
    {
        var h = LibraryAs("Assembly").Without("src/Lib/Lib.csproj").With($"src/Lib/Lib.{extension}", "<Project />");

        h.ParseOne("src/Lib", Component(h)).Only<DotnetCompilation>().ProjectFile.Should().Be(MetaHarness.Root / "src/Lib" / $"Lib.{extension}");
    }

    [Fact]
    public void Assembly_IsCompiledAndVersionedButNeverPacked()
    {
        var h = LibraryAs("Assembly");

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.Only<DotnetCompilation>().Versioned.Should().BeTrue();
        outcome.Actions.Should().ContainSingle();
    }

    [Theory]
    [InlineData("CliTool", true)]
    [InlineData("Analyser", false)]
    public void CliToolsAndAnalysers_AreAlwaysPackedWithDotnetPack(string contents, bool isTool)
    {
        var h = LibraryAs(contents);

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.HasErrors.Should().BeFalse();
        outcome.Only<DotnetCompilation>().Versioned.Should().BeTrue();
        outcome.Only<DotnetPack>().Should().Match<DotnetPack>(p => (p is DotnetTool) == isTool && (p is DotnetAnalyser) == !isTool && p.Name == "Lib");
    }

    [Theory]
    [InlineData("CliTool", "cli tool")]
    [InlineData("Analyser", "analyser")]
    public void CliToolsAndAnalysers_CannotUsePaket(string contents, string described)
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/LibraryWithPaket").Edit("src/Lib/build.toml", t => t.Replace("'Library'", $"'{contents}'", StringComparison.Ordinal));

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.Errors.Should().Equal($"[paket] is not valid when contents are '{described}', paket can't pack one. Set the pack properties in the project file instead");
        outcome.Actions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("UnitTest", typeof(DotnetUnitTest))]
    [InlineData("IntegrationTest", typeof(DotnetIntegrationTest))]
    public void TestProjects_AreCompiledUnversionedAndRun(string contents, Type testAction)
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/TestProject").Edit("src/Lib.Tests/build.toml", t => t.Replace("'UnitTest'", $"'{contents}'", StringComparison.Ordinal));

        var outcome = h.ParseOne("src/Lib.Tests", Component(h));

        outcome.Only<DotnetCompilation>().Versioned.Should().BeFalse();
        var test = outcome.Actions.OfType<DotnetTest>().Single();
        test.GetType().Should().Be(testAction);
        test.CoverageIncludes.Should().Equal("[Lib]*");
        test.CoverageExcludes.Should().Equal("[Lib]*.Generated");
        outcome.Of<DotnetPack>().Should().BeEmpty();
    }

    [Fact]
    public void ATestProjectWithoutACoverageTable_HasNoCoverageFilters()
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/TestProject").Edit("src/Lib.Tests/build.toml", t => t[..t.IndexOf("[coverage]", StringComparison.Ordinal)]);

        var test = h.ParseOne("src/Lib.Tests", Component(h)).Actions.OfType<DotnetTest>().Single();

        test.CoverageIncludes.Should().BeEmpty();
        test.CoverageExcludes.Should().BeEmpty();
    }

    [Fact]
    public void ContentsThatAreNotARecognisedKind_AreAnError()
    {
        var h = LibraryAs("Libary");

        h.ParseOne("src/Lib", Component(h)).Errors.Should().Equal("'Libary' is not a valid Dotnet package type.");
    }

    [Theory]
    [InlineData("[package]\ncontents = 'Library'\n")]
    [InlineData("[dotnet]\n")]
    [InlineData("")]
    public void AMetaFileWithoutBothAPackageAndADotnetTable_IsNotADotnetPackage(string toml)
    {
        var h = Library().With("src/Lib/build.toml", toml);

        var outcome = h.ParseOne("src/Lib", Component(h));

        outcome.Actions.Should().BeEmpty();
        outcome.HasErrors.Should().BeFalse();
    }

    private static MetaHarness Executable() => new MetaHarness().Fixture("Meta/Dotnet/Executable");

    [Fact]
    public void Executable_IsCompiledPublishedAndMadeIntoAnApplicationImage()
    {
        var h = Executable();

        var outcome = h.ParseOne("src/App", Component(h));

        outcome.HasErrors.Should().BeFalse();
        outcome.Only<DotnetCompilation>().Versioned.Should().BeTrue();
        outcome.Only<DotnetPublish>().Should().Match<DotnetPublish>(p => !p.SelfContained && p.TargetFramework == "net8.0" && p.Runtime == null && p.ProjectFile == Csproj("src/App"));
        var image = outcome.Only<ApplicationImage>();
        image.Name.Should().Be("app");
        image.LocalBase.Should().Be("dotnet");
        image.Tags.Should().Equal("x");
        image.RootDir.Should().Be(MetaHarness.Root / "src/App" / "bin" / "Release" / "net8.0" / "publish");
        outcome.Of<DotnetPack>().Should().BeEmpty();
    }

    [Fact]
    public void ASelfContainedExecutable_PublishesForItsRuntime()
    {
        var h = Executable().Edit("src/App/build.toml", t => t.Replace("selfContained = false", "selfContained = true\nruntime = 'linux-x64'", StringComparison.Ordinal));

        var publish = h.ParseOne("src/App", Component(h)).Only<DotnetPublish>();

        publish.SelfContained.Should().BeTrue();
        publish.Runtime.Should().Be("linux-x64");
    }

    [Theory]
    [InlineData("selfContained = false\n", "", "[dotnet] needs 'selfContained(bool)' when contents are 'executable'")]
    [InlineData("targetFramework = 'net8.0'\n", "", "[dotnet] needs 'targetFramework' when contents are 'executable'")]
    [InlineData("selfContained = false", "selfContained = true", "[dotnet] when selfContained=True Runtime must be specified")]
    public void AnExecutableMissingPublishSettings_IsAnErrorAndMakesNothing(string replaced, string with, string expected)
    {
        var h = Executable().Edit("src/App/build.toml", t => t.Replace(replaced, with, StringComparison.Ordinal));

        var outcome = h.ParseOne("src/App", Component(h));

        outcome.Errors.Should().Equal(expected);
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void AnExecutableMissingEveryPublishSetting_ReportsThemAll()
    {
        var h = Executable().Edit("src/App/build.toml", t => t.Replace("selfContained = false\n", string.Empty, StringComparison.Ordinal).Replace("targetFramework = 'net8.0'\n", string.Empty, StringComparison.Ordinal));

        h.ParseOne("src/App", Component(h)).Errors.Should().HaveCount(2);
    }

    [Fact]
    public void AnExecutableWithoutADockerTable_IsAnError()
    {
        var h = Executable().Edit("src/App/build.toml", t => t[..t.IndexOf("[docker]", StringComparison.Ordinal)]);

        var outcome = h.ParseOne("src/App", Component(h));

        outcome.Errors.Should().Equal("Skipped dotnet application docker image as was unable to parse docker info");
        outcome.Of<ApplicationImage>().Should().BeEmpty();
    }

    [Fact]
    public void AnExecutableWithoutADockerfile_IsAnError()
    {
        var h = Executable().Without("src/App/app.dockerfile");

        h.ParseOne("src/App", Component(h)).Errors.Should().Equal("Unable to locate a docker image for this dotnet application");
    }

    [Fact]
    public void AnExecutableWithSeveralDockerfiles_IsAnError()
    {
        var h = Executable().With("src/App/b.dockerfile");

        h.ParseOne("src/App", Component(h)).Errors.Should().Equal("Multiple docker images found for this dotnet application");
    }

    private sealed class NoSolutionState : IDotNetSolutionState
    {
        public AbsolutePath? BuildSolutionPath => null;
        public AbsolutePath? UnitTestSolutionPath => null;
        public AbsolutePath? IntegrationTestSolutionPath => null;
    }
}
