using System;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Internal;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.DotNet.Tests;

// Everything DotNetService does once the solutions exist: restore, compile, publish, test, pack and push, with the dotnet
// and nuget command lines faked and the files real (a temporary directory).
public sealed class DotNetServiceBuildTests : IDisposable
{
    private readonly FakeDotNetCli _cli = new();
    private readonly FakeBuildContext _context = new();
    private readonly FakeNugetPushCli _push = new();
    private readonly IFileRegistry _registry;
    private readonly TempRepository _repo = new();
    private readonly SolutionState _solutions = new();

    public DotNetServiceBuildTests()
    {
        this._registry = TestCore.FileRegistry(this._repo.FileSystem, keepFilesOnDisk: true);
    }

    private AbsolutePath Temp => this._repo.Root / ".build_temp" / "dotnet";

    public void Dispose()
    {
        this._registry.Dispose();
        this._repo.Dispose();
    }

    private DotNetService Service() => new(
        this._context,
        this._solutions,
        new DotNetSettings { Configuration = "Release", DotnetTempDirectory = this.Temp, NuGetPackageDirectory = this._repo.Root / "packages", NuGetPromoteDirectory = this._repo.Root / "promote" },
        this._cli,
        this._push,
        new NugetService<NugetV3Feed>(this._repo.FileSystem, new FakeNugetPackageDownloader()),
        this._repo.FileSystem,
        this._registry);

    private static VersionedBuildItem Item(string name, string folder, Version? updated, params IBuildAction[] actions) =>
        new([.. actions])
        {
            Name = name,
            ItemFolder = (AbsolutePath)folder,
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = updated },
        };

    private AbsolutePath Project(string name) => this._repo.Root / "src" / name / $"{name}.csproj";

    private void Items(params VersionedBuildItem[] items) => this._context.BuildItems = TestCore.Items(items);

    // ---- the plain pass-throughs ------------------------------------------------------------------------------------------------

    // ---- formatting and style (the lint step) -----------------------------------------------------------------------------------

    // the build solution holds every compiled project, tests included, so it is the one the formatter is run on
    [Fact]
    public void Format_VerifiesTheBuildSolution_AndPassesWhenTheCodeConforms()
    {
        this._solutions.SetBuildSolution(this.Temp / "build.sln");
        this._solutions.SetUnitTestSolution(this.Temp / "unit-test.sln");

        this.Service().Format(applyFixes: false);

        this._cli.Formats.Should().Equal((this.Temp / "build.sln", true));
    }

    [Fact]
    public void Format_WithNoBuildSolution_IsABuildConfigurationError()
    {
        var act = () => this.Service().Format(applyFixes: false);

        act.Should().Throw<BuildConfigurationException>().WithMessage("*no build solution*");
        this._cli.Formats.Should().BeEmpty();
    }

    [Fact]
    public void Format_WhenTheCodeDoesNotConform_FailsSayingHowToFixIt()
    {
        this._solutions.SetBuildSolution(this.Temp / "build.sln");
        this._cli.CodeConforms = false;

        var act = () => this.Service().Format(applyFixes: false);

        act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("--LintFix");
    }

    [Fact]
    public void Format_WhenApplyingFixes_FixesInsteadOfVerifyingAndNeverFails()
    {
        this._solutions.SetBuildSolution(this.Temp / "build.sln");
        this._cli.CodeConforms = false;

        var act = () => this.Service().Format(applyFixes: true);

        act.Should().NotThrow();
        this._cli.Formats.Should().ContainSingle().Which.VerifyOnly.Should().BeFalse();
    }

    [Fact]
    public void Restore_RestoresTheBuildSolution()
    {
        this._solutions.SetBuildSolution(this.Temp / "build.sln");

        this.Service().Restore();

        this._cli.Restores.Should().Equal(this.Temp / "build.sln");
    }

    [Fact]
    public void Compile_BuildsTheBuildSolution()
    {
        this._solutions.SetBuildSolution(this.Temp / "build.sln");

        this.Service().Compile();

        this._cli.Builds.Should().Equal(this.Temp / "build.sln");
    }
    [Fact]
    public void BuildAnalysers_BuildsEveryAnalyserOfTheRepositoryWhetherOrNotItChanged()
    {
        this.Items(
            Item("Changed", $"{this._repo.Root}/src/Changed", new Version(1, 1, 0), new DotnetAnalyser { Name = "Changed", ProjectFile = this.Project("Changed") }),
            Item("Same", $"{this._repo.Root}/src/Same", null, new DotnetAnalyser { Name = "Same", ProjectFile = this.Project("Same") }));

        this.Service().BuildAnalysers();

        this._cli.Builds.Should().BeEquivalentTo([this.Project("Changed"), this.Project("Same")]);
    }

    [Fact]
    public void BuildAnalysers_LeavesOtherPackagesAlone()
    {
        this.Items(
            Item("Lib", $"{this._repo.Root}/src/Lib", new Version(1, 1, 0), new DotnetPack { Name = "Lib", ProjectFile = this.Project("Lib") }),
            Item("Tool", $"{this._repo.Root}/src/Tool", new Version(1, 1, 0), new DotnetTool { Name = "Tool", ProjectFile = this.Project("Tool") }),
            Item("Analyser", $"{this._repo.Root}/src/Analyser", null, new DotnetAnalyser { Name = "Analyser", ProjectFile = this.Project("Analyser") }));

        this.Service().BuildAnalysers();

        this._cli.Builds.Should().Equal(this.Project("Analyser"));
    }


    [Fact]
    public void Publish_PublishesOnlyTheProjectsThatChanged()
    {
        this.Items(
            Item("Changed", $"{this._repo.Root}/src/Changed", new Version(1, 1, 0), new DotnetPublish { ProjectFile = this.Project("Changed"), SelfContained = false, TargetFramework = "net8.0" }),
            Item("Same", $"{this._repo.Root}/src/Same", null, new DotnetPublish { ProjectFile = this.Project("Same"), SelfContained = false, TargetFramework = "net8.0" }));

        this.Service().Publish();

        this._cli.Publishes.Should().Equal(this.Project("Changed"));
    }

    [Fact]
    public void NugetPack_PacksOnlyThePackagesThatChanged()
    {
        this.Items(
            Item("Changed", $"{this._repo.Root}/src/Changed", new Version(1, 1, 0), new DotnetPack { ProjectFile = this.Project("Changed"), Name = "Changed" }),
            Item("Same", $"{this._repo.Root}/src/Same", null, new DotnetPack { ProjectFile = this.Project("Same"), Name = "Same" }));

        this.Service().NugetPack();

        this._cli.Packs.Should().Equal(this.Project("Changed"));
    }

    // ---- stamping versions -----------------------------------------------------------------------------------------------------

    private void ALibraryAt(Version version, BuildType buildType)
    {
        this._repo.Fixture("DotNet/Versioning/Sdk");
        this._context.BuildType = buildType;
        this.Items(Item("Lib", $"{this._repo.Root}/src/Lib", version,
            new DotnetCompilation { ProjectFile = this.Project("Lib"), Versioned = true },
            new DotnetPack { ProjectFile = this.Project("Lib"), Name = "Lib" }));
    }

    private string Property(string name) => XDocument.Parse(this._repo.Read("src/Lib/Lib.csproj")).Root!.Element("PropertyGroup")!.Element(name)!.Value;

    [Fact]
    public void ApplyVersioning_StampsTheVersionTheBuildCalculatedAndNamesThePackage()
    {
        this.ALibraryAt(new Version(1, 2, 3, "rc", "5"), BuildType.Branch);

        this.Service().ApplyVersioning();

        var commit = this._context.GitRepository.Commit;
        this.Property("Version").Should().Be("1.2.3");
        this.Property("AssemblyVersion").Should().Be("1.2.3");
        this.Property("FileVersion").Should().Be("1.2.3.5");
        this.Property("InformationalVersion").Should().Be($"1.2.3-rc.5.{commit}", "the commit is in it so an assembly can be traced to where it was built from");
        this.Property("PackageId").Should().Be("Lib");
        this.Property("PackageVersion").Should().Be("1.2.3-rc.5", "the package keeps the full version, prerelease and number included");
    }

    [Fact]
    public void ApplyVersioning_ForAReleaseCandidate_StampsTheReleaseVersionOnTheAssemblyButKeepsThePackageVersion()
    {
        // an rc is promoted to the release without being rebuilt, so what is compiled already carries the final version
        this.ALibraryAt(new Version(1, 2, 3, "rc", "5"), BuildType.ReleaseCandidate);

        this.Service().ApplyVersioning();

        this.Property("Version").Should().Be("1.2.3");
        this.Property("FileVersion").Should().Be("1.2.3.0");
        this.Property("InformationalVersion").Should().Be($"1.2.3.{this._context.GitRepository.Commit}");
        this.Property("PackageVersion").Should().Be("1.2.3-rc.5");
    }

    [Fact]
    public void ApplyVersioning_LeavesAProjectThatDidNotChangeAlone()
    {
        this._repo.Fixture("DotNet/Versioning/Sdk");
        var original = this._repo.Read("src/Lib/Lib.csproj");
        this.Items(Item("Lib", $"{this._repo.Root}/src/Lib", null, new DotnetCompilation { ProjectFile = this.Project("Lib"), Versioned = true }));

        this.Service().ApplyVersioning();

        this._repo.Read("src/Lib/Lib.csproj").Should().Be(original);
    }

    [Fact]
    public void ApplyVersioning_LeavesAProjectNotMarkedVersionedAlone()
    {
        this._repo.Fixture("DotNet/Versioning/Sdk");
        var original = this._repo.Read("src/Lib/Lib.csproj");
        this.Items(Item("Lib", $"{this._repo.Root}/src/Lib", new Version(1, 1, 0), new DotnetCompilation { ProjectFile = this.Project("Lib"), Versioned = false }));

        this.Service().ApplyVersioning();

        this._repo.Read("src/Lib/Lib.csproj").Should().Be(original);
    }

    // ---- running tests ---------------------------------------------------------------------------------------------------------------

    private void UnitTests(params (string Includes, string Excludes)[] projects)
    {
        this._solutions.SetUnitTestSolution(this.Temp / "unit-test.sln");
        this.Items([.. projects.Select((p, i) => Item($"Tests{i}", $"{this._repo.Root}/src/Tests{i}", null,
            new DotnetUnitTest { ProjectFile = this.Project($"Tests{i}"), CoverageIncludes = Split(p.Includes), CoverageExcludes = Split(p.Excludes) }))]);
    }

    private static string[] Split(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private XElement RunSettings(string name = "DotnetUnitTest") => XDocument.Load(this.Temp / "test" / $"{name}.runsettings").Root!;

    private static string Configured(XElement settings, string node) =>
        settings.Element("DataCollectionRunSettings")!.Element("DataCollectors")!.Element("DataCollector")!.Element("Configuration")!.Element(node)!.Value;

    [Fact]
    public void RunUnitTests_RunsTheUnitTestSolutionWithRunSettingsCarryingEveryProjectsCoverageFilters()
    {
        this.UnitTests(("[Lib]*,[Shared]*", "[Lib]*.Generated"), ("[Lib]*,[Other]*", "[Other]*.Generated"));

        this.Service().RunUnitTests(generateCoverageReport: false);

        this._cli.Tests.Should().Equal(this.Temp / "unit-test.sln");
        var settings = this.RunSettings();
        Configured(settings, "Include").Should().Be("[Lib]*,[Shared]*,[Other]*", "the filters of every project, each once");
        Configured(settings, "Exclude").Should().Be("[Lib]*.Generated,[Other]*.Generated,[Tests0]*,[Tests1]*", "theirs, then every test project's own assembly");
    }

    [Fact]
    public void RunUnitTests_NeverMeasuresTheTestProjectsThemselves_EvenWithNoFiltersOfTheirOwn()
    {
        this.UnitTests(("", ""), ("", ""));

        this.Service().RunUnitTests(generateCoverageReport: false);

        Configured(this.RunSettings(), "Exclude").Should().Be("[Tests0]*,[Tests1]*");
    }

    [Fact]
    public void RunUnitTests_ReadsTheResultsOfEveryTestProject()
    {
        this.UnitTests(("", ""));
        this._repo.Fixture("DotNet/Junit/TwoProjects", into: ".build_temp/dotnet/unit-test");

        this.Service().RunUnitTests(generateCoverageReport: false);

        var summaries = this._context.UnitTestSummaries.OrderBy(s => s.ProjectName, StringComparer.Ordinal).ToArray();
        summaries.Select(s => s.ProjectName).Should().Equal("Lib.Tests", "Other.Tests");
        summaries[0].Total.Should().Be(5);
        summaries[0].Failed.Should().Be(2, "a failure and an error both count");
        summaries[0].Skipped.Should().Be(1);
        summaries[0].Duration.Should().Be(TimeSpan.FromSeconds(2));
        summaries[0].FailedTests.Should().Equal("Ns.Class.TestA", "Ns.Other.TestB");
        summaries[1].Total.Should().Be(1);
        summaries[1].Failed.Should().Be(0);
    }

    [Fact]
    public void RunUnitTests_WithNoResults_RecordsNone()
    {
        this.UnitTests(("", ""));

        this.Service().RunUnitTests(generateCoverageReport: false);

        this._context.UnitTestSummaries.Should().BeEmpty();
    }

    [Fact]
    public void RunUnitTests_WhenTheTestsFail_StillRecordsWhatFailedBeforeThrowing()
    {
        this.UnitTests(("", ""));
        this._repo.Fixture("DotNet/Junit/Failing", into: ".build_temp/dotnet/unit-test");
        this._cli.TestException = new InvalidOperationException("tests failed");

        var act = () => this.Service().RunUnitTests(generateCoverageReport: true);

        act.Should().Throw<InvalidOperationException>().WithMessage("tests failed");
        this._context.UnitTestSummaries.Should().ContainSingle().Which.FailedTests.Should().HaveCount(2);
        this._cli.CoverageReports.Should().BeEmpty("there is no coverage report for a run that failed");
    }

    [Fact]
    public void RunUnitTests_ForALocalBuild_AlsoMakesTheCoverageReportForTheVersionBuilt()
    {
        this.UnitTests(("", ""));

        this.Service().RunUnitTests(generateCoverageReport: true);

        this._cli.CoverageReports.Should().Equal(this.Temp / "coverage" / "unit");
    }

    [Fact]
    public void RunUnitTests_ASecondTime_ReusesTheRunSettingsItWrote()
    {
        this.UnitTests(("[Lib]*", ""));
        var service = this.Service();

        service.RunUnitTests(generateCoverageReport: false);
        var first = this._repo.Read(".build_temp/dotnet/test/DotnetUnitTest.runsettings");
        service.RunUnitTests(generateCoverageReport: false);

        this._repo.Read(".build_temp/dotnet/test/DotnetUnitTest.runsettings").Should().Be(first);
    }

    [Fact]
    public void RunIntegrationTests_RunsTheIntegrationSolutionAndReportsSeparately()
    {
        this._solutions.SetIntegrationTestSolution(this.Temp / "int-test.sln");
        this.Items(Item("Int", $"{this._repo.Root}/src/Int", null, new DotnetIntegrationTest { ProjectFile = this.Project("Int"), CoverageIncludes = ["[Lib]*"] }));
        this._repo.Fixture("DotNet/Junit/Failing", into: ".build_temp/dotnet/integration-test");

        this.Service().RunIntegrationTests(generateCoverageReport: true);

        this._cli.Tests.Should().Equal(this.Temp / "int-test.sln");
        Configured(this.RunSettings("DotnetIntegrationTest"), "Include").Should().Be("[Lib]*");
        this._context.IntegrationTestSummaries.Should().ContainSingle();
        this._context.UnitTestSummaries.Should().BeEmpty();
        this._cli.CoverageReports.Should().Equal(this.Temp / "coverage" / "integration");
    }

    // ---- pushing and promoting packages ------------------------------------------------------------------------------------------

    private void APackageOnDisk(string file)
    {
        this._repo.With($"packages/{file}");
        this.Items(
            Item("Lib", $"{this._repo.Root}/src/Lib", new Version(1, 2, 3), new DotnetPack { ProjectFile = this.Project("Lib"), Name = "Lib" }),
            Item("Same", $"{this._repo.Root}/src/Same", null, new DotnetPack { ProjectFile = this.Project("Same"), Name = "Same" }));
    }

    [Fact]
    public void NugetPush_PushesThePackagesBuiltThisTimeToTheFeed()
    {
        this.APackageOnDisk("Lib.1.2.3.nupkg");
        this._repo.With("packages/Lib.1.0.0.nupkg").With("packages/Other.9.9.9.nupkg").With("packages/Same.1.0.0.nupkg");

        this.Service().NugetPush("https://feed.example/v3/index.json", "token");

        this._push.Pushes.Should().ContainSingle();
        this._push.Pushes[0].Packages.Should().Equal(this._repo.Root / "packages" / "Lib.1.2.3.nupkg");
        this._push.Pushes[0].Feed.Should().Be("https://feed.example/v3/index.json");
        this._push.Pushes[0].Token.Should().Be("token");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NugetPush_WithoutAFeed_PushesNothing(string? feed)
    {
        this.APackageOnDisk("Lib.1.2.3.nupkg");

        this.Service().NugetPush(feed, "token");

        this._push.Pushes.Should().BeEmpty();
    }

    [Fact]
    public void NugetPush_WithNothingBuilt_AndNoFeed_PushesNothing()
    {
        this.Items();

        this.Service().NugetPush(null, null);

        this._push.Pushes.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "token")]
    [InlineData("https://feed.example/v3/index.json", null)]
    [InlineData("https://feed.example/v3/index.json", " ")]
    public async Task PromoteAsync_WithoutAFeedAndToken_PromotesNothing(string? feed, string? token)
    {
        this.Items(Item("Lib", $"{this._repo.Root}/src/Lib", null, new DotnetPack { ProjectFile = this.Project("Lib"), Name = "Lib" }));

        await this.Service().PromoteAsync(feed, token);

        this._push.Pushes.Should().BeEmpty();
    }

    private sealed class SolutionState : IDotNetSolutionStateMutator
    {
        public AbsolutePath? BuildSolutionPath { get; private set; }
        public AbsolutePath? UnitTestSolutionPath { get; private set; }
        public AbsolutePath? IntegrationTestSolutionPath { get; private set; }

        public void SetBuildSolution(AbsolutePath solutionPath) => this.BuildSolutionPath = solutionPath;
        public void SetUnitTestSolution(AbsolutePath solutionPath) => this.UnitTestSolutionPath = solutionPath;
        public void SetIntegrationTestSolution(AbsolutePath solutionPath) => this.IntegrationTestSolutionPath = solutionPath;
    }
}
