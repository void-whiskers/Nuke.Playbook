using System;
using System.Collections.Generic;
using System.Linq;
using Nuke.Common.Utilities;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.DotNet.Cli;
using Nuke.Playbook.EndToEnd.Harness.Fakes;
using Nuke.Playbook.Internal.Models;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Octopus;
using Nuke.Playbook.Octopus.Cli;
using Nuke.Playbook.Paket.Cli;
using Nuke.Playbook.TestHelpers.Fakes;
using SimpleInjector;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <summary>
/// A repository with a single package, <c>src/Lib</c> (a packable library unless told otherwise), at a released version, run through
/// <see cref="DotNetBuild"/> with the dotnet CLI faked. The shared starting point for the release-cycle
/// tests: each test sets the branch, CI host and git state for the build it is simulating, then runs it.
/// </summary>
internal sealed class PackageScenario : IDisposable
{
    public const string Package = "src/Lib";

    public const string Repo = "acme/lib";

    public const string OtherPackage = "src/Other";

    /// <param name="releasedVersion">The last released version.</param>
    /// <param name="fixture">The embedded fixture holding the repository's files - by default one packable library.</param>
    /// <param name="type">Whether the builds run as a build server's or as a developer's machine's.</param>
    public PackageScenario(string releasedVersion = "1.0.0", string fixture = "PackageKinds/Library", WarGameType type = WarGameType.Server)
    {
        this.Fixture = E2EFixture.OnDisk(type).Fixture(fixture);
        this.Paket = new FakePaketCli(this.Fixture.FileSystem, this.Fixture.Root);
        this.NugetPackages.Feed = this.NugetPush;
        this.OctopusPackages.Feed = this.NugetPush;

        // the last release: its tag, and the component versions recorded when it was cut
        this.Fixture.Git.SeedTag(releasedVersion);
        this.Fixture.Git.SeedTag("component-versions", ComponentVersions(releasedVersion));
        this.Fixture.Git.ChangedFiles = [$"{Package}/Class1.cs"];
    }

    public E2EFixture Fixture { get; }

    public FakeDotNetCli DotNet { get; } = new();

    public FakeDockerCli Docker { get; } = new();

    public FakePaketCli Paket { get; }

    public FakeNugetPushCli NugetPush { get; } = new();

    /// <summary>The image scanners the build has, which a build gets by adding a scanner plugin.</summary>
    public List<FakeDockerScanner> Scanners { get; } = [];

    public FakeOctopusClient Octopus { get; } = new();

    public FakeOctopusPackageDownloader OctopusPackages { get; } = new();

    public FakeNugetPackageDownloader NugetPackages { get; } = new();

    /// <summary>When false the build downloads packages from the NuGet feed it is configured with, instead of the fake.</summary>
    public bool FakeNugetFeed { get; set; } = true;

    /// <summary>When false the build pushes packages with the real <c>dotnet nuget push</c>, instead of the fake. The packages must exist: see <see cref="FakeDotNetCli.WritePackages"/>.</summary>
    public bool FakeNugetPush { get; set; } = true;

    public void Dispose() => this.Fixture.Dispose();

    /// <summary>The next run must have run these targets to success - see <see cref="E2EFixture.Expecting"/>.</summary>
    public PackageScenario Expecting(params string[] targets)
    {
        this.Fixture.Expecting(targets);
        return this;
    }

    /// <summary>The next run must have failed in these targets - see <see cref="E2EFixture.ExpectingFailure"/>.</summary>
    public PackageScenario ExpectingFailure(params string[] targets)
    {
        this.Fixture.ExpectingFailure(targets);
        return this;
    }

    /// <summary>The next run must have had the fakes report this work - see <see cref="E2EFixture.ExpectingWork"/>.</summary>
    public PackageScenario ExpectingWork(params string[] work)
    {
        this.Fixture.ExpectingWork(work);
        return this;
    }

    /// <summary>The next simulated build is a push to <paramref name="branch"/> on GitHub Actions.</summary>
    public PackageScenario PushBuild(string branch, long runId = 100)
    {
        this.Fixture.Environment.IsReleaseMajorScheduled = false;
        this.Fixture.Environment.IsReleaseHotFixScheduled = false;
        this.Fixture.Environment.IsServerBuild = true;
        this.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn(branch, this.Fixture.Root);
        this.Fixture.Environment.Ci = new GitHubCiHost(Repo, runId, branch, null, null, null, "ci-token", $"https://github.com/{Repo}/actions/runs/{runId}");
        return this;
    }

    /// <summary>
    /// The next simulated build is the manually triggered ReleaseMajor workflow. The fake environment cannot read
    /// which targets Nuke scheduled, so it is told.
    /// </summary>
    public PackageScenario ReleaseMajorWorkflow()
    {
        this.PushBuild("main");
        this.Fixture.Environment.IsReleaseMajorScheduled = true;
        return this;
    }

    /// <summary>The next simulated build is the manually triggered ReleaseHotFix workflow - see <see cref="ReleaseMajorWorkflow"/>.</summary>
    public PackageScenario ReleaseHotFixWorkflow()
    {
        this.PushBuild("main");
        this.Fixture.Environment.IsReleaseHotFixScheduled = true;
        return this;
    }

    /// <summary>The next simulated build is pull request <paramref name="number"/> from <paramref name="source"/> into <paramref name="target"/>.</summary>
    public PackageScenario PullRequestBuild(string source, string target, int number, long runId = 200)
    {
        this.Fixture.Environment.IsReleaseMajorScheduled = false;
        this.Fixture.Environment.IsReleaseHotFixScheduled = false;
        this.Fixture.Environment.IsServerBuild = true;
        this.Fixture.Environment.Repository = FakeBuildEnvironment.RepositoryOn($"{number}/merge", this.Fixture.Root);
        this.Fixture.Environment.Ci = new GitHubCiHost(Repo, runId, $"{number}/merge", source, target, number, "ci-token", $"https://github.com/{Repo}/actions/runs/{runId}");
        return this;
    }

    public static string ComponentVersions(string version) => ComponentVersions(version, Package);

    public static string ComponentVersions(string version, params string[] packages) =>
        new BuildTagData { Components = packages.Select(p => new BuildItemVersionData { RelativePath = p, Version = version }).ToArray() }.ToJson();

    /// <summary>
    /// Adds a second packable library, <see cref="OtherPackage"/>, released at the same version as the first. Only the first
    /// has changed since: pass the files that have changed to say otherwise.
    /// </summary>
    public PackageScenario WithSecondLibrary(string releasedVersion = "1.0.0", params string[] changedFiles)
    {
        this.Fixture
            .WithFile($"{OtherPackage}/build.toml", this.Fixture.FileSystem.File.ReadAllText(this.Fixture.Root / Package / "build.toml"))
            .WithFile($"{OtherPackage}/Other.csproj", this.Fixture.FileSystem.File.ReadAllText(this.Fixture.Root / Package / "Lib.csproj"))
            .WithFile($"{OtherPackage}/Class1.cs", this.Fixture.FileSystem.File.ReadAllText(this.Fixture.Root / Package / "Class1.cs"));
        this.Fixture.Git.SeedTag("component-versions", ComponentVersions(releasedVersion, Package, OtherPackage));
        this.Fixture.Git.ChangedFiles = changedFiles.Length > 0 ? changedFiles : [$"{Package}/Class1.cs"];
        return this;
    }

    public E2EResult Run(PlaybookTarget? entry = null, Action<Container, IPluginContext>? configure = null) =>
        this.Fixture.Type == WarGameType.Local ? this.Run<LocalDotNetBuild>(entry, configure) : this.Run<DotNetBuild>(entry, configure);

    /// <summary>Runs a build class other than the plain dotnet one (one that also has, say, the octopus plugin).</summary>
    public E2EResult Run<TBuild>(PlaybookTarget? entry = null, Action<Container, IPluginContext>? configure = null)
        where TBuild : Playbook, new() =>
        this.Fixture.Run<TBuild>((container, context) =>
        {
            container.RegisterInstance<IDotNetCli>(this.DotNet);
            container.RegisterInstance<IDockerCli>(this.Docker);
            foreach (var scanner in this.Scanners)
            {
                container.Collection.AppendInstance<Nuke.Playbook.Docker.Scanning.IDockerScanner>(scanner);
            }

            container.RegisterInstance<IPaketCli>(this.Paket);
            if (this.FakeNugetPush)
            {
                container.RegisterInstance<INugetPushCli>(this.NugetPush);
            }

            container.RegisterInstance<IOctopusClient>(this.Octopus);
            container.RegisterInstance<IPackageDownloader<OctopusFeed>>(this.OctopusPackages);
            if (this.FakeNugetFeed)
            {
                container.RegisterInstance<IPackageDownloader<NugetV3Feed>>(this.NugetPackages);
                container.RegisterInstance<IPackageDownloader<SbomFeed>>(this.NugetPackages);
            }

            configure?.Invoke(container, context);
        }, entry);
}
