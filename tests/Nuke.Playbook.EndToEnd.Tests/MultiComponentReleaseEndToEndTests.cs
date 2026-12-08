using System.Linq;
using AwesomeAssertions;
using Nuke.Common.Utilities;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.Internal.Models;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// A repository with two libraries taken through a release: what happens to the one that did not change, and to the release
// when part of it cannot be completed. [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class MultiComponentReleaseEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public MultiComponentReleaseEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private E2EResult Run(PackageScenario scenario, PlaybookTarget? entry = null)
    {
        scenario.Fixture.Output = this._output;
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        return result;
    }

    private static PackageScenario TwoLibraries(params string[] changedFiles) => TwoLibrariesOn("release-1.1.0", changedFiles);

    private static PackageScenario TwoLibrariesOn(string releaseBranch, params string[] changedFiles)
    {
        var scenario = new PackageScenario();
        scenario.WithSecondLibrary("1.0.0", changedFiles);
        scenario.Fixture.Git.RemoteBranches = [releaseBranch];
        scenario.Fixture.Github.DefaultBranch = releaseBranch;
        return scenario;
    }

    [Fact]
    public void ReleaseCandidate_OnlyBumpsAndPacksTheLibraryThatChanged()
    {
        using var scenario = TwoLibraries($"{PackageScenario.Package}/Class1.cs");

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack").ExpectingWork("dotnet: pack Lib.csproj"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.1\.0-rc\.\d+");
        result.Log.Should().NotMatchRegex(@"src/Other @ 1\.0\.0 => 1\.1\.0");
        scenario.DotNet.Packs.Select(p => p.Name).Should().ContainSingle().Which.Should().Be("Lib.csproj");
    }


    [Fact]
    public void ReleaseCandidate_WhenAMergedPullRequestHasTheVersionAllLabel_BumpsAndPacksEveryLibrary()
    {
        using var scenario = TwoLibraries($"{PackageScenario.Package}/Class1.cs");
        scenario.Fixture.Git.CommitMessages = ["fix: the thing (#12)"];
        scenario.Fixture.Github.IssueLabels["12"] = ["version:all"];

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.1\.0-rc\.\d+").And.MatchRegex(@"src/Other @ 1\.0\.0 => 1\.1\.0-rc\.\d+");
        scenario.DotNet.Packs.Select(p => p.Name).Should().BeEquivalentTo(["Lib.csproj", "Other.csproj"]);
    }

    [Fact]
    public void ReleaseCandidate_WhenNoMergedPullRequestHasTheLabel_BumpsOnlyWhatChanged()
    {
        using var scenario = TwoLibraries($"{PackageScenario.Package}/Class1.cs");
        scenario.Fixture.Git.CommitMessages = ["fix: the thing (#12)"];
        scenario.Fixture.Github.IssueLabels["12"] = ["bug"];

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.IssueLabelRequests.Should().ContainSingle().Which.Should().BeEquivalentTo(["12"]);
        scenario.DotNet.Packs.Select(p => p.Name).Should().ContainSingle().Which.Should().Be("Lib.csproj");
    }

    [Fact]
    public void PullRequestBuild_WithTheVersionAllLabel_VersionsEveryLibrary()
    {
        using var scenario = TwoLibraries($"{PackageScenario.Package}/Class1.cs");
        scenario.Fixture.Github.PrLabels = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { "Version:All" };

        var result = this.Run(scenario.PullRequestBuild("fix/thing", "release-1.1.0", number: 5).Expecting("CoreWorkflowTasks"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.1\.0").And.MatchRegex(@"src/Other @ 1\.0\.0 => 1\.1\.0");
        scenario.Fixture.Github.IssueLabelRequests.Should().BeEmpty("a pull request build has its own labels");
    }
    [Fact]
    public void ReleaseCandidate_WhenBothLibrariesChanged_BumpsBoth()
    {
        using var scenario = TwoLibraries($"{PackageScenario.Package}/Class1.cs", $"{PackageScenario.OtherPackage}/Class1.cs");

        scenario.Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks");
        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.1\.0-rc\.\d+");
        result.Log.Should().MatchRegex(@"src/Other @ 1\.0\.0 => 1\.1\.0-rc\.\d+");
        scenario.DotNet.Packs.Select(p => p.Name).Should().BeEquivalentTo(["Lib.csproj", "Other.csproj"]);
    }

    [Fact]
    public void ThePromoteWorkflow_WhenOneLibrariesCandidateIsMissingFromTheFeed_ReleasesNothing()
    {
        using var scenario = TwoLibraries($"{PackageScenario.Package}/Class1.cs", $"{PackageScenario.OtherPackage}/Class1.cs");
        scenario.Fixture
            .WithParameter("NugetFeed", "https://nuget.example/v3")
            .WithParameter("NugetToken", "FEED-TOKEN");
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        scenario.NugetPush.Pushes.Clear();
        scenario.NugetPackages.Failing.Add("Other");

        var release = this.Run(scenario.PushBuild("main", runId: 103).ExpectingFailure("DotNetPromote"), PlaybookTarget.Promote);

        release.ExitCode.Should().NotBe(0);
        var git = scenario.Fixture.Git;
        git.GetTagsMergedInto("main").Should().NotContain("1.1.0", "a release that could not be completed is not tagged");
        git.GetTagRefs("vnext-*").Should().NotBeEmpty("the versioning marker stays so the promote can be run again");
        scenario.Fixture.Github.CreateReleaseCalls.Should().BeEmpty();
        scenario.Fixture.Github.SetDefaultBranchCalls.Should().BeEmpty();
        scenario.Fixture.Git.RemoteBranches.Should().BeEquivalentTo(["release-1.1.0"], "the release branch is only replaced once the release is done");
        scenario.NugetPush.Pushes.Should().BeEmpty("nothing is pushed at the release version when a package could not be promoted");
    }

    [Fact]
    public void ReleaseCandidate_OnAMajorRelease_BumpsEveryLibraryEvenWhenOnlyOneChanged()
    {
        using var scenario = TwoLibrariesOn("release-2.0.0", $"{PackageScenario.Package}/Class1.cs");

        var result = this.Run(scenario.PushBuild("release-2.0.0", runId: 101).Expecting("DotNetNugetPack").ExpectingWork("dotnet: Lib.csproj", "dotnet: Other.csproj"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 2\.0\.0-rc\.\d+");
        result.Log.Should().MatchRegex(@"src/Other @ 1\.0\.0 => 2\.0\.0-rc\.\d+");
        scenario.DotNet.Packs.Select(p => p.Name).Should().BeEquivalentTo(["Lib.csproj", "Other.csproj"]);
    }

    [Fact]
    public void ReleaseCandidate_OnAMajorRelease_TakesEachLibrarysMajorFromItsOwnVersion()
    {
        using var scenario = TwoLibrariesOn("release-2.0.0", $"{PackageScenario.Package}/Class1.cs");
        scenario.Fixture.Git.SeedTag("component-versions", new BuildTagData
        {
            Components =
            [
                new BuildItemVersionData { RelativePath = PackageScenario.Package, Version = "1.0.0" },
                new BuildItemVersionData { RelativePath = PackageScenario.OtherPackage, Version = "3.4.5" },
            ],
        }.ToJson());

        var result = this.Run(scenario.PushBuild("release-2.0.0", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 2\.0\.0-rc\.\d+");
        result.Log.Should().MatchRegex(@"src/Other @ 3\.4\.5 => 4\.0\.0-rc\.\d+");
    }

    [Fact]
    public void ReleaseCandidate_OnAHotFix_OnlyBumpsTheLibraryThatChanged()
    {
        using var scenario = TwoLibrariesOn("release-1.0.1", $"{PackageScenario.Package}/Class1.cs");

        var result = this.Run(scenario.PushBuild("release-1.0.1", runId: 101).Expecting("DotNetNugetPack").ExpectingWork("dotnet: pack Lib.csproj"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Lib @ 1\.0\.0 => 1\.0\.1-rc\.\d+");
        result.Log.Should().NotMatchRegex(@"src/Other @ 1\.0\.0 => ");
        scenario.DotNet.Packs.Select(p => p.Name).Should().ContainSingle().Which.Should().Be("Lib.csproj");
    }

    [Fact]
    public void ReleaseCandidate_OnAMajorRelease_LeavesTestProjectsUnversioned()
    {
        using var scenario = TwoLibrariesOn("release-2.0.0", $"{PackageScenario.Package}/Class1.cs");
        scenario.Fixture
            .WithFile("tests/Lib.Tests/build.toml", "[package]\ncontents = 'UnitTest'\n\n[dotnet]\n")
            .WithFile("tests/Lib.Tests/Lib.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net8.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");

        var result = this.Run(scenario.PushBuild("release-2.0.0", runId: 101).Expecting("DotNetNugetPack"));

        result.ExitCode.Should().Be(0, result.Log);
        result.Log.Should().MatchRegex(@"src/Other @ 1\.0\.0 => 2\.0\.0-rc\.\d+");
        result.Log.Should().Contain("Lib.Tests").And.NotMatchRegex(@"tests/Lib\.Tests @ \S+ => ");
    }
}
