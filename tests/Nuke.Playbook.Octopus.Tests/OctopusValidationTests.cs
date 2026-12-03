using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Common.Git;
using Nuke.Playbook.Octopus.Internal;
using Nuke.Playbook.TestHelpers;
using Octopus.Client.Model;
using Xunit;

namespace Nuke.Playbook.Octopus.Tests;

// What the component asks the Octopus server about the projects the meta files release to, and what it does with the answer.
public class OctopusValidationTests
{
    private static ReleaseTemplatePackage Needs(string packageId, string step = "Deploy", bool resolvable = true) =>
        new() { PackageId = packageId, ActionName = step, IsResolvable = resolvable };

    [Fact]
    public async Task WhenOctopusIsNotInUse_NothingIsLookedUp()
    {
        var h = new MetaHarness().Fixture("Meta/Octopus/DotnetDeployment");

        var outcome = await h.ParseOneAsync("src/App", new OctopusComponent());

        outcome.HasErrors.Should().BeFalse();
    }

    [Fact]
    public async Task EachProject_IsCheckedOnceWithThePackagesTheItemsReleasingToItProduce()
    {
        var h = new MetaHarness().Fixture("Meta/Octopus/DotnetDeployment");
        var service = new FakeService();

        var outcome = await h.ParseOneAsync("src/App", new OctopusComponent(service));

        outcome.HasErrors.Should().BeFalse();
        var (project, produced) = service.Checked.Should().ContainSingle().Which;
        project.Should().Be(("Default", "web"));
        produced.Should().Equal("App.Deployment");
    }

    [Fact]
    public async Task AProblemTheServerReports_IsAnErrorOnTheMetaFileThatReleasesToThatProject()
    {
        var h = new MetaHarness().Fixture("Meta/Octopus/TwoApps");
        var service = new FakeService();
        service.Problems[("Platform", "api")] = ["Octopus project 'api' does not exist in space 'Platform'"];

        var outcomes = await h.ParseAsync(new OctopusComponent(service));

        outcomes.Single(o => string.Equals(o.Name, "Two", StringComparison.Ordinal)).Errors.Should().Equal("Octopus project 'api' does not exist in space 'Platform'");
        outcomes.Single(o => string.Equals(o.Name, "One", StringComparison.Ordinal)).HasErrors.Should().BeFalse();
        service.Checked.Select(c => c.Project).Should().BeEquivalentTo([("Default", "web"), ("Default", "worker"), ("Platform", "api")]);
    }

    [Fact]
    public void APackageTheProcessNeedsThatTheBuildDoesNotProduce_IsAProblem()
    {
        var problems = OctopusReleaseValidation.MissingPackages("web", "00.Development", [Needs("App.Deployment"), Needs("Other.Deployment", "Migrate")], ["App.Deployment"]);

        problems.Should().ContainSingle().Which.Should().Contain("'Other.Deployment'").And.Contain("'Migrate'").And.Contain("'web'");
    }

    [Fact]
    public void APackageWhoseIdIsAVariable_CannotBeMatchedAndIsLeftAlone()
    {
        OctopusReleaseValidation.MissingPackages("web", "00.Development", [Needs("#{Package}", resolvable: false)], []).Should().BeEmpty();
    }

    [Fact]
    public void ThePackagesOfAStepUsedTwice_AreReportedOnce()
    {
        OctopusReleaseValidation.MissingPackages("web", "00.Development", [Needs("X"), Needs("X")], []).Should().ContainSingle();
    }

    [Fact]
    public void APackageTheBuildProducesThatTheProcessNeverUses_IsReported()
    {
        OctopusReleaseValidation.UnusedPackages([Needs("App.Deployment")], ["App.Deployment", "Spare.Deployment"]).Should().Equal("Spare.Deployment");
    }

    // IOctopusService is internal, which NSubstitute cannot proxy without widening InternalsVisibleTo, so this is a plain double
    private sealed class FakeService : IOctopusService
    {
        public Dictionary<(string Space, string Project), string[]> Problems { get; } = [];

        public List<((string Space, string Project) Project, string[] Produced)> Checked { get; } = [];

        public Task<IReadOnlyCollection<string>> ValidateReleaseAsync(string space, string projectName, IReadOnlyCollection<string> producedPackageIds)
        {
            this.Checked.Add(((space, projectName), producedPackageIds.ToArray()));
            return Task.FromResult<IReadOnlyCollection<string>>(this.Problems.GetValueOrDefault((space, projectName)) ?? []);
        }

        public Task PushDeploymentPackagesAsync() => throw new NotSupportedException();

        public Task CreateDeploymentsAsync(string buildInfoLink, GitRepository repository) => throw new NotSupportedException();

        public Task PushSbomPackageAsync(string buildInfoLink, GitRepository repository) => throw new NotSupportedException();

        public Task PromoteSbomPackageAsync(string buildInfoLink, GitRepository repository) => throw new NotSupportedException();

        public Task PromoteAsync(string buildInfoLink, GitRepository repository) => throw new NotSupportedException();

        public Task RefreshDeploymentsAsync() => throw new NotSupportedException();
    }
}
