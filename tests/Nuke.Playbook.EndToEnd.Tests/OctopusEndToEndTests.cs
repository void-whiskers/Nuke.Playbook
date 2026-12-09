using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Nuke.Playbook.EndToEnd.Harness.Fakes;
using Octopus.Client.Model;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Tests;

// A library whose deployment package goes to Octopus: what is pushed as build information, the release created for each project,
// what happens when the project is missing or the release exists, the deployments the lifecycle starts and the one a pull request
// label asks for. The Octopus server is a fake that answers from what the test sets up and records what it is asked.
// [Collection] - see BareBuildEndToEndTests.
[Collection(EndToEndRuns.Name)]
public class OctopusEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public OctopusEndToEndTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private static PackageScenario Scenario(Action<FakeOctopusClient>? configure = null)
    {
        var scenario = new PackageScenario();
        scenario.Fixture
            .Edit("src/Lib/build.toml", t => t.Replace("'Library'\n", "'Library'\ndeploymentPackage = true\n", StringComparison.Ordinal) + "\n[octopus]\nprojects = ['web']\n")
            .WithParameter("LocalOctopus", "true")
            .WithParameter("OctopusUrl", "https://octopus.example")
            .WithParameter("OctopusToken", "API-KEY");
        scenario.Octopus.WithProject("Default", "web", ("Lib.Deployment", "Deploy", "Lib.Deployment"));
        configure?.Invoke(scenario.Octopus);
        return scenario;
    }

    private E2EResult Run(PackageScenario scenario, PlaybookTarget? target = null)
    {
        var result = scenario.Run<OctopusBuild>(target);
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public void ABranchBuild_PushesBuildInformationAndCreatesAReleaseInTheDevelopmentChannel()
    {
        using var scenario = Scenario();
        scenario.PushBuild("feat/octo").Expecting("OctopusDeploymentPackagesPush", "OctopusCreateDeployments")
            .ExpectingWork("octopus: push build information Lib.Deployment 1.1.0-octo.1", "octopus: create release 1.1.0-octo.1 in Default");

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var information = scenario.Octopus.BuildInformation.Should().ContainSingle().Which;
        information.PackageId.Should().Be("Lib.Deployment");
        information.Version.Should().Be("1.1.0-octo.1");
        var (space, release) = scenario.Octopus.CreatedReleases.Should().ContainSingle().Which;
        space.Should().Be("Default");
        release.ChannelId.Should().Be("Channels-00.Development");
        release.Version.Should().Be("1.1.0-octo.1", "a project deploying one package takes that package's version");
        release.SelectedPackages.Should().ContainSingle().Which.Should().Match<SelectedPackage>(p => p.ActionName == "Deploy" && p.PackageReferenceName == "Lib.Deployment" && p.Version == "1.1.0-octo.1");
    }


    [Fact]
    public void AReleaseOfAProjectWhoseProcessAlsoUsesAnUnchangedPackage_GivesThatPackageItsCurrentVersion()
    {
        // the deployment process of 'web' uses both libraries' deployment packages; only Lib has changed, but Octopus wants a version for each
        using var scenario = Scenario(octopus => octopus.WithProject("Default", "web", ("Lib.Deployment", "Deploy", "Lib.Deployment"), ("Other.Deployment", "DeployOther", "Other.Deployment")));
        scenario.WithSecondLibrary("1.0.0");
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusCreateDeployments");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (_, release) = scenario.Octopus.CreatedReleases.Should().ContainSingle().Which;
        release.SelectedPackages.Should().HaveCount(2);
        release.SelectedPackages.Should().Contain(p => p.ActionName == "Deploy" && p.Version == "1.1.0-octo.1", "it changed");
        release.SelectedPackages.Should().Contain(p => p.ActionName == "DeployOther" && p.Version == "1.0.0", "it did not, so it stays at the version it was released at");
    }
    [Fact]
    public void AProjectThatDoesNotExistInOctopus_FailsTheBuildBeforeAnythingIsBuilt()
    {
        using var scenario = Scenario();
        scenario.Fixture.Edit("src/Lib/build.toml", t => t.Replace("['web']", "['missing']", StringComparison.Ordinal));
        scenario.PushBuild("feat/octo");

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
        scenario.Octopus.BuildInformation.Should().BeEmpty();
        result.Log.Should().Contain("Octopus project 'missing' does not exist in space 'Default'");
    }

    [Fact]
    public void ASpaceThatDoesNotExistInOctopus_FailsTheBuildBeforeAnythingIsBuilt()
    {
        using var scenario = Scenario(octopus => octopus.MissingSpaces.Add("Apps"));
        scenario.Fixture.Edit("src/Lib/build.toml", t => t.Replace("projects = ['web']", "projects = ['web']\nspace = 'Apps'", StringComparison.Ordinal));
        scenario.PushBuild("feat/octo");

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Octopus space 'Apps' does not exist");
    }

    [Fact]
    public void AProjectWithoutTheChannelForTheBuild_FailsTheBuildBeforeAnythingIsBuilt()
    {
        using var scenario = Scenario(octopus => octopus.MissingChannels.Add("00.Development"));
        scenario.PushBuild("feat/octo");

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        result.Log.Should().Contain("Octopus project 'web' has no channel '00.Development'");
    }

    [Fact]
    public void AProcessNeedingAPackageTheBuildDoesNotProduce_FailsTheBuildBeforeAnythingIsBuilt()
    {
        using var scenario = Scenario(octopus => octopus.WithProject("Default", "web",
            ("Lib.Deployment", "Deploy", "Lib.Deployment"),
            ("Elsewhere.Package", "DeployElsewhere", "Elsewhere.Package")));
        scenario.PushBuild("feat/octo");

        scenario.ExpectingFailure("CoreBoot");
        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
        result.Log.Should().Contain("needs package 'Elsewhere.Package'");
    }

    [Fact]
    public void TheNotesOfTheIssuesAPullRequestNames_AreTheOctopusReleaseNotes()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.CommitMessages = ["feat: resize widgets, closes #12"];
        scenario.Fixture.Github.ReleaseNotes =
        [
            new() { IssueId = "12", IssueTitle = "Resize widgets", IssueUrl = "https://github.com/acme/lib/issues/12", Notes = "Widgets can now be resized." },
            new() { IssueId = "99", IssueTitle = "Unrelated", IssueUrl = "https://github.com/acme/lib/issues/99", Notes = "Nothing to do with this change." },
        ];
        scenario.PullRequestBuild("feat/octo", "release-1.1.0", number: 5);

        scenario.Expecting("OctopusCreateDeployments");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (_, release) = scenario.Octopus.CreatedReleases.Should().ContainSingle().Which;
        release.ReleaseNotes.Should().Contain("Widgets can now be resized.").And.Contain("Resize widgets").And.NotContain("Nothing to do with this change.");
    }

    [Fact]
    public void AReleaseThatAlreadyExists_IsTakenAsDoneAndNothingElseIsCreated()
    {
        // what a retried release finds: the release a run that failed later had already made
        using var scenario = Scenario(octopus => octopus.ExistingReleases.Add("web/1.1.0-octo.1"));
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusDeploymentPackagesPush", "OctopusCreateDeployments");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.CreatedReleases.Should().BeEmpty("it is there already");
        result.Log.Should().Contain("Release already exists for project 'web'").And.Contain("nothing to create");
    }

    [Fact]
    public void AReleaseOctopusRefusesToCreate_FailsTheBuild()
    {
        using var scenario = Scenario(octopus => octopus.CreateReleaseFailure = new InvalidOperationException("the lifecycle has no phases"));
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusDeploymentPackagesPush").ExpectingFailure("OctopusCreateDeployments");
        var result = this.Run(scenario);

        result.ExitCode.Should().NotBe(0);
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
        result.Log.Should().Contain("One or more octopus projects failed to create successfully!");
        result.Log.Should().Contain("Failed to create octopus project 'web'");
    }

    [Fact]
    public void ALifecycleThatDeploysAutomatically_IsNotGivenASecondDeployment()
    {
        using var scenario = Scenario(octopus => octopus.WithAutomaticDeployments("Development"));
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusCreateDeployments").ExpectingWork("octopus: create release");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.CreatedReleases.Should().ContainSingle();
        scenario.Octopus.CreatedDeployments.Should().BeEmpty("the lifecycle makes that deployment itself");
    }

    [Fact]
    public void APullRequestLabelledToDeploy_DeploysTheReleaseToThatEnvironment()
    {
        using var scenario = Scenario(octopus => octopus.WithEnvironment("Staging"));
        scenario.PullRequestBuild("feat/octo", "release-1.1.0", number: 11).Expecting("OctopusCreateDeployments").ExpectingWork("octopus: create release", "octopus: create deployment");
        scenario.Fixture.Github.PrLabels = new HashSet<string>(StringComparer.Ordinal) { "deploy:Staging" };

        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (_, deployment) = scenario.Octopus.CreatedDeployments.Should().ContainSingle().Which;
        deployment.EnvironmentId.Should().Be("Environments-Staging");
        deployment.ReleaseId.Should().Be(scenario.Octopus.CreatedReleases.Single().Release.Id);
    }

    [Fact]
    public void AReleaseBranchBuild_CreatesTheReleaseInTheReleasesChannel()
    {
        using var scenario = Scenario();
        scenario.PushBuild("release-1.1.0", runId: 101);

        scenario.Expecting("OctopusCreateDeployments", "CoreWorkflowTasks").ExpectingWork("octopus: create release");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (_, release) = scenario.Octopus.CreatedReleases.Should().ContainSingle().Which;
        release.ChannelId.Should().Be("Channels-01.Releases");
    }

    [Fact]
    public void ABranchBuild_PushesTheDeploymentPackageToTheSpacesBuiltInFeed()
    {
        using var scenario = Scenario();
        scenario.Paket.Produces("Lib.Deployment", "1.1.0-octo.1");
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusDeploymentPackagesPush", "OctopusCreateDeployments", "DotNetNugetPush").ExpectingWork("nuget push: Lib.Deployment");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        var (packages, feed, token) = scenario.NugetPush.Pushes.Should().ContainSingle(p => p.Feed != null && p.Feed.StartsWith("https://octopus.example", StringComparison.Ordinal)).Which;
        feed.Should().Be("https://octopus.example/Spaces-Default/nuget/packages");
        token.Should().Be("API-KEY");
        packages.Select(p => p.Name).Should().Equal("Lib.Deployment.1.1.0-octo.1.nupkg");
    }

    [Fact]
    public void ThePromoteWorkflow_DownloadsTheReleaseCandidateFromTheSpaceAndPushesItBackAtTheReleaseVersion()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("OctopusRefreshDeployments", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        scenario.NugetPush.Pushes.Clear();

        var result = this.Run(scenario.PushBuild("main", runId: 103).Expecting("OctopusPromote", "DotNetPromote", "OctopusCreateDeployments", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.OctopusPackages.Downloaded.Should().ContainSingle().Which.Should().MatchRegex(@"^Default/Lib\.Deployment\.1\.1\.0-rc\.\d+$");
        var (packages, feed, token) = scenario.NugetPush.Pushes.Should().ContainSingle().Which;
        feed.Should().Be("https://octopus.example/Spaces-Default/nuget/packages");
        token.Should().Be("API-KEY");
        packages.Select(p => p.Name).Should().Equal("Lib.Deployment.1.1.0.nupkg");
    }


    // the software bills of materials package is a deployment package: Octopus is where it goes, and a project that lists it in its process is given its version
    private static PackageScenario SbomScenario()
    {
        var scenario = Scenario(octopus => octopus.WithProject("Default", "web", ("Lib.Deployment", "Deploy", "Lib.Deployment"), ("Demo.sbom", "Sbom", "Demo.sbom")));
        scenario.Fixture.SbomPackageId = "Demo.sbom";
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        return scenario;
    }

    [Fact]
    public void AReleaseCandidate_PushesTheSbomPackageToTheSpaceLikeADeploymentPackage_AndNotToAFeedOfItsOwn_AndSelectsItInTheRelease()
    {
        using var scenario = SbomScenario();

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("OctopusSbomPush", "OctopusCreateDeployments"));

        result.ExitCode.Should().Be(0, result.Log);
        var (packages, feed, token) = scenario.NugetPush.Pushes.Should().ContainSingle(p => p.Packages.Any(x => x.Name.StartsWith("Demo.sbom.", StringComparison.Ordinal))).Which;
        feed.Should().Be("https://octopus.example/Spaces-Default/nuget/packages");
        token.Should().Be("API-KEY");
        packages.Single().Name.Should().MatchRegex(@"^Demo\.sbom\.1\.1\.0-rc\.\d+\.nupkg$");
        var (_, release) = scenario.Octopus.CreatedReleases.Should().ContainSingle().Which;
        release.SelectedPackages.Should().Contain(p => p.ActionName == "Sbom" && p.PackageReferenceName == "Demo.sbom" && p.Version.StartsWith("1.1.0-rc.", StringComparison.Ordinal));
        scenario.Octopus.BuildInformation.Should().Contain(b => b.PackageId == "Demo.sbom");
    }


    // two libraries releasing to two spaces; only a project of the first lists the bills of materials in its process
    private static PackageScenario TwoSpacesScenario(bool theFirstListsTheSbomPackage)
    {
        var scenario = Scenario(octopus => octopus
            .WithProject("Default", "web", theFirstListsTheSbomPackage
                ? [("Lib.Deployment", "Deploy", "Lib.Deployment"), ("Demo.sbom", "Sbom", "Demo.sbom")]
                : [("Lib.Deployment", "Deploy", "Lib.Deployment")])
            .WithProject("Other", "portal", ("Other.Deployment", "Deploy", "Other.Deployment")));
        scenario.WithSecondLibrary("1.0.0", $"{PackageScenario.Package}/Class1.cs", $"{PackageScenario.OtherPackage}/Class1.cs");
        scenario.Fixture.Edit("src/Other/build.toml", t => t.Replace("projects = ['web']", "projects = ['portal']\nspace = 'Other'", StringComparison.Ordinal));
        scenario.Fixture.SbomPackageId = "Demo.sbom";
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";
        return scenario;
    }

    [Fact]
    public void TheSbomPackage_IsPushedOnlyToTheSpacesWhoseDeploymentProcessListsIt()
    {
        using var scenario = TwoSpacesScenario(theFirstListsTheSbomPackage: true);

        var result = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("OctopusSbomPush"));

        result.ExitCode.Should().Be(0, result.Log);
        scenario.NugetPush.Pushes.Where(p => p.Packages.Any(x => x.Name.StartsWith("Demo.sbom.", StringComparison.Ordinal))).Select(p => p.Feed)
            .Should().Equal("https://octopus.example/Spaces-Default/nuget/packages");
    }

    [Fact]
    public void WhenNoDeploymentProcessListsTheSbomPackage_ItIsNotPushedAnywhere_AndTheReleaseMakesTheBillsOfTheWholeRepositoryItself()
    {
        using var scenario = TwoSpacesScenario(theFirstListsTheSbomPackage: false);

        var candidate = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("OctopusSbomPush"));

        candidate.ExitCode.Should().Be(0, candidate.Log);
        scenario.NugetPush.Pushes.Should().NotContain(p => p.Packages.Any(x => x.Name.StartsWith("Demo.sbom.", StringComparison.Ordinal)), "nobody uses it");
        candidate.Log.Should().Contain("No Octopus deployment process lists Demo.sbom");

        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetRestore", "DotNetSbomRemake"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        release.StatusOf("OctopusSbomPromote").Should().NotBe("Succeeded", "the candidate pushed no package to promote");
        scenario.Fixture.Github.ReleaseAssets.Keys.Should().BeEquivalentTo(
            [("1.1.0", "Lib.dotnet.cdx.json"), ("1.1.0", "Lib.Deployment.dotnet.cdx.json"), ("1.1.0", "Other.dotnet.cdx.json"), ("1.1.0", "Other.Deployment.dotnet.cdx.json")],
            "the release has a bill of every .NET item of the repository");
        scenario.Fixture.Github.ReleaseAssets.Values.Should().NotContain(v => v.Contains("-rc.", StringComparison.Ordinal), "they are made at the release versions");
    }
    [Fact]
    public void ThePromoteWorkflow_PromotesTheSbomPackageInTheSpace_AndAttachesItsFilesToTheRelease()
    {
        using var scenario = SbomScenario();
        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("OctopusSbomPush")).ExitCode.Should().Be(0);
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("CoreWorkflowTasks")).ExitCode.Should().Be(0);
        scenario.NugetPush.Pushes.Clear();

        var result = this.Run(scenario.PushBuild("main", runId: 103).Expecting("OctopusPromote", "OctopusSbomPromote", "OctopusCreateDeployments"), PlaybookTarget.Promote);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.OctopusPackages.Downloaded.Should().Contain(d => System.Text.RegularExpressions.Regex.IsMatch(d, @"^Default/Demo\.sbom\.1\.1\.0-rc\.\d+$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)));
        scenario.NugetPush.Pushes.Should().Contain(p => p.Feed == "https://octopus.example/Spaces-Default/nuget/packages" && p.Packages.Any(x => x.Name == "Demo.sbom.1.1.0.nupkg"));
        scenario.Fixture.Github.ReleaseAssets.Keys.Should().BeEquivalentTo([("1.1.0", "Lib.Deployment.dotnet.cdx.json"), ("1.1.0", "Lib.dotnet.cdx.json")], "the library and its deployment package each have one");
        scenario.Fixture.Github.ReleaseAssets.Values.Should().NotContain(v => v.Contains("-rc.", StringComparison.Ordinal));
    }
    [Fact]
    public void TheWholeReleaseCycle_CreatesTheReleaseInTheReleasesChannelThenInTheProductionChannel_AndNothingForTheVersioningPullRequest()
    {
        using var scenario = Scenario();
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        var afterTheCandidate = scenario.Octopus.CreatedReleases.Count;
        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7).Expecting("OctopusRefreshDeployments", "CoreWorkflowTasks")).ExitCode.Should().Be(0);
        var afterTheVersioningPullRequest = scenario.Octopus.CreatedReleases.Count;
        this.Run(scenario.PushBuild("main", runId: 103).Expecting("OctopusPromote", "DotNetPromote", "OctopusCreateDeployments", "CoreWorkflowTasks"), PlaybookTarget.Promote).ExitCode.Should().Be(0);

        scenario.Octopus.CreatedReleases.Take(afterTheCandidate).Select(r => r.Release.ChannelId).Should().Equal("Channels-01.Releases");
        afterTheVersioningPullRequest.Should().Be(afterTheCandidate, "the versioning pull request releases nothing");
        scenario.Octopus.CreatedReleases.Skip(afterTheVersioningPullRequest).Select(r => r.Release.ChannelId).Should().Equal("Channels-02.Production");
    }

    [Fact]
    public void APullRequestLabelledToDeployToAnEnvironmentThatDoesNotExist_StillCreatesTheReleaseButDeploysNothing()
    {
        using var scenario = Scenario();
        scenario.PullRequestBuild("feat/octo", "release-1.1.0", number: 12);
        scenario.Fixture.Github.PrLabels = new HashSet<string>(StringComparer.Ordinal) { "deploy:Nowhere" };

        scenario.Expecting("OctopusCreateDeployments", "CoreWorkflowTasks").ExpectingWork("octopus: create release");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.CreatedReleases.Should().ContainSingle();
        scenario.Octopus.CreatedDeployments.Should().BeEmpty();
        result.Log.Should().Contain("Requested deployment environment 'Nowhere' not found");
    }

    [Fact]
    public void AnAutomaticDeploymentOctopusHasNotMadeYet_IsWaitedForThenReportedAsPending()
    {
        using var scenario = Scenario(octopus =>
        {
            octopus.WithAutomaticDeployments("Development");
            octopus.AutomaticDeploymentsAppear = false;
        });
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusCreateDeployments");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.CreatedReleases.Should().ContainSingle();
        scenario.Octopus.DeploymentSearches.Should().Be(3, "it looks for the deployment three times before giving up");
    }

    [Theory]
    [InlineData(TaskState.Queued, "(In Progress)")]
    [InlineData(TaskState.Executing, "(In Progress)")]
    [InlineData(TaskState.Success, "(Completed)")]
    [InlineData(TaskState.Failed, "(Not Deployed)")]
    [InlineData(TaskState.Canceled, "(Not Deployed)")]
    [InlineData(TaskState.TimedOut, "(Not Deployed)")]
    public void AnAutomaticDeployment_IsReportedOnThePullRequestInTheStateOctopusHasItIn(TaskState state, string reported)
    {
        using var scenario = Scenario(octopus =>
        {
            octopus.WithAutomaticDeployments("Development");
            octopus.DeploymentTaskState = state;
        });
        scenario.PullRequestBuild("feat/octo", "release-1.1.0", number: 12);

        scenario.Expecting("OctopusCreateDeployments", "CoreWorkflowTasks");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Fixture.Github.UpsertCommentCalls.Should().Contain(c => c.Body.Contains(reported, StringComparison.Ordinal));
    }

    [Fact]
    public void AProjectDeployingMoreThanOnePackage_TakesTheBuildVersionForTheRelease()
    {
        using var scenario = Scenario(octopus => octopus.WithProject("Default", "web",
            ("Lib.Deployment", "Deploy", "Lib.Deployment"),
            ("#{OtherPackage}", "DeployOther", "OtherPackage")));
        scenario.PushBuild("feat/octo");

        scenario.Expecting("OctopusCreateDeployments").ExpectingWork("octopus: create release");
        var result = this.Run(scenario);

        var (_, release) = scenario.Octopus.CreatedReleases.Should().ContainSingle().Which;
        result.ExitCode.Should().Be(0, result.Log);
        release.Version.Should().Be("1.1.0-octo.1");
    }

    [Fact]
    public void ABuildWithNoOctopusTable_CreatesNoReleases()
    {
        using var scenario = Scenario();
        scenario.Fixture.Edit("src/Lib/build.toml", t => t.Replace("\n[octopus]\nprojects = ['web']\n", string.Empty, StringComparison.Ordinal));
        scenario.PushBuild("feat/octo");

        scenario.Expecting("DotNetNugetPush");
        var result = this.Run(scenario);

        result.ExitCode.Should().Be(0, result.Log);
        scenario.Octopus.CreatedReleases.Should().BeEmpty();
    }
}
