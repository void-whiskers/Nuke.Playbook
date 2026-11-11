using System;
using System.IO;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Internal;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.DotNet.Tests;

public class DotNetServiceTests
{
    private static AbsolutePath TestTempDir => (AbsolutePath)Path.Combine(Path.GetTempPath(), $"playbook-tests-{Guid.NewGuid():N}");

    [Fact]
    public void CreateSolutions_WithNoCompiledProjects_DoesNothing()
    {
        var fileSystem = new FileSystem();
        using var fileRegistry = TestCore.FileRegistry(fileSystem);
        var buildContext = new FakeBuildContext { BuildItems = Items() };
        var solutionState = new FakeDotNetSolutionState();
        var cli = new FakeDotNetCli();
        var service = new DotNetService(buildContext, solutionState, Settings(), cli, new FakeNugetPushCli(), new NugetService<NugetV3Feed>(fileSystem, new FakeNugetPackageDownloader()), fileSystem, fileRegistry);

        service.CreateSolutions();

        solutionState.BuildSolutionPath.Should().BeNull();
        cli.CreatedSolutions.Should().BeEmpty();
    }

    [Fact]
    public void CreateSolutions_WithOnlyCompiledProjects_CreatesBuildSolutionOnly()
    {
        var fileSystem = new FileSystem();
        using var fileRegistry = TestCore.FileRegistry(fileSystem);
        var buildContext = new FakeBuildContext
        {
            BuildItems = Items(Item("ComponentA", new DotnetCompilation { ProjectFile = (AbsolutePath)"/repo/ComponentA/ComponentA.csproj", Versioned = true })),
        };
        var solutionState = new FakeDotNetSolutionState();
        var cli = new FakeDotNetCli();
        var service = new DotNetService(buildContext, solutionState, Settings(), cli, new FakeNugetPushCli(), new NugetService<NugetV3Feed>(fileSystem, new FakeNugetPackageDownloader()), fileSystem, fileRegistry);

        service.CreateSolutions();

        solutionState.BuildSolutionPath.Should().NotBeNull();
        solutionState.UnitTestSolutionPath.Should().BeNull();
        solutionState.IntegrationTestSolutionPath.Should().BeNull();
        cli.CreatedSolutions.Should().ContainSingle();
        cli.ProjectsAddedToSolution.Should().ContainSingle(p => p.Project == (AbsolutePath)"/repo/ComponentA/ComponentA.csproj");
    }

    [Fact]
    public void CreateSolutions_WithCompiledAndUnitTestProjects_CreatesBothSolutions()
    {
        var fileSystem = new FileSystem();
        using var fileRegistry = TestCore.FileRegistry(fileSystem);
        var buildContext = new FakeBuildContext
        {
            BuildItems = Items(
                Item("ComponentA", new DotnetCompilation { ProjectFile = (AbsolutePath)"/repo/ComponentA/ComponentA.csproj", Versioned = true }),
                Item("ComponentA.Tests", new DotnetUnitTest { ProjectFile = (AbsolutePath)"/repo/ComponentA.Tests/ComponentA.Tests.csproj" })),
        };
        var solutionState = new FakeDotNetSolutionState();
        var cli = new FakeDotNetCli();
        var service = new DotNetService(buildContext, solutionState, Settings(), cli, new FakeNugetPushCli(), new NugetService<NugetV3Feed>(fileSystem, new FakeNugetPackageDownloader()), fileSystem, fileRegistry);

        service.CreateSolutions();

        solutionState.BuildSolutionPath.Should().NotBeNull();
        solutionState.UnitTestSolutionPath.Should().NotBeNull();
        solutionState.IntegrationTestSolutionPath.Should().BeNull();
        cli.CreatedSolutions.Should().HaveCount(2);
    }

    [Fact]
    public void CreateSolutions_WhenASolutionIsAlreadyThere_RefusesRatherThanOverwriteIt()
    {
        var temp = TestTempDir;
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(temp / "solutions" / "build" / "build.sln", new MockFileData(string.Empty));
        using var fileRegistry = TestCore.FileRegistry(fileSystem);
        var buildContext = new FakeBuildContext
        {
            BuildItems = Items(Item("ComponentA", new DotnetCompilation { ProjectFile = (AbsolutePath)"/repo/ComponentA/ComponentA.csproj", Versioned = true })),
        };
        var cli = new FakeDotNetCli();
        var service = new DotNetService(buildContext, new FakeDotNetSolutionState(), Settings(temp), cli, new FakeNugetPushCli(), new NugetService<NugetV3Feed>(fileSystem, new FakeNugetPackageDownloader()), fileSystem, fileRegistry);

        var create = service.CreateSolutions;

        create.Should().Throw<InvalidOperationException>().WithMessage("*already exists*");
        cli.CreatedSolutions.Should().BeEmpty("nothing is created over what is there");
    }

    [Fact]
    public void CreateSolutions_PutsEachSolutionInAFolderOfItsOwn()
    {
        var fileSystem = new FileSystem();
        using var fileRegistry = TestCore.FileRegistry(fileSystem);
        var buildContext = new FakeBuildContext
        {
            BuildItems = Items(
                Item("ComponentA", new DotnetCompilation { ProjectFile = (AbsolutePath)"/repo/ComponentA/ComponentA.csproj", Versioned = true }),
                Item("ComponentA.Tests", new DotnetUnitTest { ProjectFile = (AbsolutePath)"/repo/ComponentA.Tests/ComponentA.Tests.csproj" }),
                Item("ComponentA.IntegrationTests", new DotnetIntegrationTest { ProjectFile = (AbsolutePath)"/repo/ComponentA.IntegrationTests/ComponentA.IntegrationTests.csproj" })),
        };
        var cli = new FakeDotNetCli();
        var service = new DotNetService(buildContext, new FakeDotNetSolutionState(), Settings(), cli, new FakeNugetPushCli(), new NugetService<NugetV3Feed>(fileSystem, new FakeNugetPackageDownloader()), fileSystem, fileRegistry);

        service.CreateSolutions();

        cli.CreatedSolutions.Should().HaveCount(3);
        cli.CreatedSolutions.Select(solution => solution.Parent).Should().OnlyHaveUniqueItems("tools that look for the solution beside a project fail when a folder holds several");
    }

    private static DotNetSettings Settings() => Settings(TestTempDir);

    private static DotNetSettings Settings(AbsolutePath temp) =>
        new()
        {
            Configuration = "Release",
            DotnetTempDirectory = temp,
            NuGetPackageDirectory = temp / "packages",
            NuGetPromoteDirectory = temp / "promote",
        };

    private static IBuildItemsCollection Items(params VersionedBuildItem[] items) =>
        TestCore.Items(items);

    private static VersionedBuildItem Item(string name, IBuildAction action) =>
        new([action])
        {
            Name = name,
            ItemFolder = (AbsolutePath)$"/repo/{name}",
            Version = new VersionSet { Original = Version.Empty, Updated = null },
        };

    private sealed class FakeDotNetSolutionState : IDotNetSolutionStateMutator
    {
        public AbsolutePath? BuildSolutionPath { get; private set; }
        public AbsolutePath? UnitTestSolutionPath { get; private set; }
        public AbsolutePath? IntegrationTestSolutionPath { get; private set; }

        public void SetBuildSolution(AbsolutePath solutionPath) => this.BuildSolutionPath = solutionPath;
        public void SetUnitTestSolution(AbsolutePath solutionPath) => this.UnitTestSolutionPath = solutionPath;
        public void SetIntegrationTestSolution(AbsolutePath solutionPath) => this.IntegrationTestSolutionPath = solutionPath;
    }
}
