using System;
using System.Linq;
using AwesomeAssertions;
using NSubstitute;
using Nuke.Playbook.Octopus.Action;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Template;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Octopus.Tests;

public class OctopusMetaTests
{
    private static MetaHarness DotnetDeployment() => new MetaHarness().Fixture("Meta/Octopus/DotnetDeployment");

    [Fact]
    public void AMetaFileWithoutAnOctopusTable_IsIgnored()
    {
        var h = DotnetDeployment().Edit("src/App/build.toml", t => t[..t.IndexOf("[octopus]", StringComparison.Ordinal)]);

        h.ParseOne("src/App", new OctopusComponent()).Actions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("projects = ['web']", "space = 'Apps'")]
    [InlineData("projects = ['web']", "projects = []")]
    public void AnOctopusTableWithoutAnyProjects_IsAnError(string replaced, string with)
    {
        var h = DotnetDeployment().Edit("src/App/build.toml", t => t.Replace(replaced, with, StringComparison.Ordinal));

        h.ParseOne("src/App", new OctopusComponent()).Errors.Should().Equal("[octopus] needs 'projects'");
    }

    [Fact]
    public void EveryProject_BecomesAReleaseInTheDefaultSpaceUnlessOneIsGiven()
    {
        var h = new MetaHarness().Fixture("Meta/Octopus/TwoApps");

        var outcomes = h.Parse(new OctopusComponent());

        outcomes.Single(o => string.Equals(o.Name, "One", StringComparison.Ordinal)).Of<OctopusRelease>().Select(r => (r.ProjectName, r.Space))
            .Should().Equal(("web", "Default"), ("worker", "Default"));
        outcomes.Single(o => string.Equals(o.Name, "Two", StringComparison.Ordinal)).Only<OctopusRelease>().Should().Match<OctopusRelease>(r => r.ProjectName == "api" && r.Space == "Platform");
    }

    [Fact]
    public void ABlankProjectName_IsSkipped()
    {
        var h = DotnetDeployment().Edit("src/App/build.toml", t => t.Replace("['web']", "['web', '']", StringComparison.Ordinal));

        h.ParseOne("src/App", new OctopusComponent()).Of<OctopusRelease>().Select(r => r.ProjectName).Should().Equal("web");
    }

    [Fact]
    public void ADotnetDeploymentPackage_PacksThePublishOutputIntoAnAppFolder()
    {
        var h = DotnetDeployment();

        var outcome = h.ParseOne("src/App", new OctopusComponent());

        var package = outcome.Only<DeploymentPackage>();
        package.Name.Should().Be("App");
        package.NativeName.Should().Be("App.Deployment");
        package.Space.Should().Be("Default");

        var file = outcome.Only<PaketFile>();
        file.TemplateType.Should().Be(TemplateType.File);
        file.Description.Should().Be("Application deployment package containing App");
        file.Files.Should().Equal("../config.json", "../shared/x.txt", "../bin/*/*/publish ==> app");
    }

    [Fact]
    public void ASqlDeploymentPackage_PacksTheProjectContentsMinusTheBuildFiles()
    {
        var h = new MetaHarness().Fixture("Meta/Octopus/SqlDeployment");

        var outcome = h.ParseOne("src/Db", new OctopusComponent());

        outcome.Only<DeploymentPackage>().Space.Should().Be("Data");
        var file = outcome.Only<PaketFile>();
        file.Description.Should().Be("Database deployment package containing Db");
        file.Files.Should().StartWith("../ ==> content");
        file.Files.Should().Contain(["!../*.*proj", "!../paket.*", "!../*.docker*", "!../build.toml", "!../.deployment/*.*"]);
    }

    [Fact]
    public void ADeploymentPackageThatIsNeitherDotnetNorSql_IsAnError()
    {
        // asked for a deployment package, and there is nothing it could contain: not something to quietly not make
        var h = DotnetDeployment().Edit("src/App/build.toml", t => t.Replace("'Executable'", "'BaseImage'", StringComparison.Ordinal).Replace("[dotnet]\n\n", string.Empty, StringComparison.Ordinal));

        var outcome = h.ParseOne("src/App", new OctopusComponent());

        outcome.Errors.Should().Equal("deploymentPackage = true is only supported for [dotnet] and [sql] packages, there is nothing to put in a deployment package here");
        outcome.Of<DeploymentPackage>().Should().BeEmpty();
    }

    [Fact]
    public void WithoutDeploymentPackageTrue_NoPackageIsMade()
    {
        var h = DotnetDeployment().Edit("src/App/build.toml", t => t.Replace("deploymentPackage = true\n", string.Empty, StringComparison.Ordinal));

        h.ParseOne("src/App", new OctopusComponent()).Of<DeploymentPackage>().Should().BeEmpty();
    }

    [Theory]
    [InlineData("Meta/Octopus/DotnetDeployment", "src/App", "App.Deployment")]
    [InlineData("Meta/Octopus/SqlDeployment", "src/Db", "Db.Deployment")]
    public void ADeploymentPackage_IsBuiltAsAPackageNamedAfterTheDeploymentInItsDeploymentFolder(string fixture, string folder, string packageName)
    {
        var file = new MetaHarness().Fixture(fixture).ParseOne(folder, new OctopusComponent()).Only<PaketFile>();
        var builder = Substitute.For<IPaketTemplateBuilder>();
        builder.WithSubPath(Arg.Any<string>()).Returns(builder);
        builder.WithName(Arg.Any<string>()).Returns(builder);

        var configured = file.Configuration(file, builder, new VersionSet { Original = Version.Parse("1.0.0"), Updated = null });

        configured.Should().BeSameAs(builder);
        builder.Received(1).WithSubPath(".deployment");
        builder.Received(1).WithName(packageName);
    }
}
