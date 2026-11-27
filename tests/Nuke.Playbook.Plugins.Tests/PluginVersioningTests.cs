using System;
using AwesomeAssertions;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Plugins.Tests;

// Which packages get a new version, given which have changed - run the way the build runs it (every component's first
// pass, then every component's second), across the plugins: a change in one kind of package versions the others that
// are built on it. The repositories are embedded fixtures; the add-ons lay one more package over a main fixture.
public sealed class PluginVersioningTests : IDisposable
{
    private readonly VersioningRepo _repo = new();

    public void Dispose() => this._repo.Dispose();

    // ---- dotnet project references ----------------------------------------------------------------------------------------
    // Core <- Api <- App, and Unrelated

    private VersioningRepo ReferenceChain() => this._repo.Fixture("Versioning/ReferenceChain");

    [Fact]
    public void AChangedProject_VersionsEveryProjectBuiltOnItDirectlyOrNot()
    {
        this.ReferenceChain().Versioned(["Core"]).Should().Equal("Api", "App", "Core");
    }

    [Fact]
    public void AChangeInTheMiddleOfAChain_VersionsOnlyWhatIsAboveIt()
    {
        this.ReferenceChain().Versioned(["Api"]).Should().Equal("Api", "App");
    }

    [Fact]
    public void AChangedLeaf_VersionsOnlyItself()
    {
        this.ReferenceChain().Versioned(["App"]).Should().Equal("App");
    }

    [Fact]
    public void AnUnrelatedProject_IsLeftAloneByAChangeElsewhere()
    {
        this.ReferenceChain().Versioned(["Unrelated"]).Should().Equal("Unrelated");
    }

    [Fact]
    public void WhenEverythingHasChanged_NothingMoreIsAdded()
    {
        this.ReferenceChain().Versioned(["Core", "Api", "App", "Unrelated"]).Should().Equal("Api", "App", "Core", "Unrelated");
    }

    [Fact]
    public void WithNothingChanged_NothingIsVersioned()
    {
        this.ReferenceChain().Versioned([]).Should().BeEmpty();
    }

    [Fact]
    public void ATestProject_IsNeverVersionedEvenWhenItReferencesAChangedProject()
    {
        this.ReferenceChain().Fixture("Versioning/Addons/CoreTests");

        this._repo.Versioned(["Core"]).Should().Equal("Api", "App", "Core");
    }

    [Fact]
    public void AChangedTestProject_IsNotVersionedEither()
    {
        this.ReferenceChain().Fixture("Versioning/Addons/CoreTests");

        this._repo.Versioned(["Core.Tests"]).Should().BeEmpty();
    }

    [Fact]
    public void AnAssemblyThatReferencesAChangedProject_IsVersionedLikeAnyOther()
    {
        this.ReferenceChain().Fixture("Versioning/Addons/Shared");

        this._repo.Versioned(["Core"]).Should().Equal("Api", "App", "Core", "Shared");
    }

    // ---- paket -------------------------------------------------------------------------------------------------------------
    // UsesPaket and AlsoUsesPaket have paket.references, NoPaket does not

    private VersioningRepo PaketPackages() => this._repo.Fixture("Versioning/PaketPackages");

    [Theory]
    [InlineData("paket.lock")]
    [InlineData("paket.dependencies")]
    public void ChangedPaketFiles_VersionEveryProjectThatUsesPaket(string changedFile)
    {
        this.PaketPackages().Versioned([], [changedFile]).Should().Equal("AlsoUsesPaket", "UsesPaket");
    }

    [Fact]
    public void ChangedPaketFiles_AlsoVersionWhatIsBuiltOnThoseProjects()
    {
        this.PaketPackages().Fixture("Versioning/Addons/Consumer");

        this._repo.Versioned([], ["paket.lock"]).Should().Equal("AlsoUsesPaket", "Consumer", "UsesPaket");
    }

    [Fact]
    public void OtherChangedFiles_DoNotVersionPaketProjects()
    {
        this.PaketPackages().Versioned([], ["README.md", "src/UsesPaket/paket.references"]).Should().BeEmpty();
    }

    // A known limitation, written down here and in docs/release-flow.md: only the repository's paket files are watched, so a change to central package
    // versions or to NuGet's own lock files versions nothing, though every project using the packages is affected.
    [Theory]
    [InlineData("Directory.Packages.props")]
    [InlineData("src/UsesPaket/packages.lock.json")]
    public void AChangedCentralPackageFile_VersionsNothing_WhichIsAKnownLimitation(string changedFile)
    {
        this.PaketPackages().Versioned([], [changedFile]).Should().BeEmpty();
    }

    [Fact]
    public void APaketLockInsideAPackage_IsNotTheRepositorysLockFile()
    {
        this.PaketPackages().Versioned([], ["src/NoPaket/paket.lock"]).Should().BeEmpty();
    }

    // ---- docker: a base image changing versions what is built on it ----------------------------------------------------------
    // Dotnet.Base <- Service, Worker (executables with an image); Plain is a library

    private VersioningRepo ImagesOnABase() => this._repo.Fixture("Versioning/ImagesOnABase");

    [Fact]
    public void AChangedBaseImage_VersionsEveryApplicationBuiltOnIt()
    {
        this.ImagesOnABase().Versioned(["Dotnet.Base"]).Should().Equal("Dotnet.Base", "Service", "Worker");
    }

    [Fact]
    public void AChangedApplication_DoesNotVersionItsBaseImageOrItsSiblings()
    {
        this.ImagesOnABase().Versioned(["Service"]).Should().Equal("Service");
    }

    [Fact]
    public void AnApplicationOnAnotherBase_IsNotVersionedByThisBasesChange()
    {
        this.ImagesOnABase().Fixture("Versioning/Addons/OnOtherBase");

        this._repo.Versioned(["Dotnet.Base"]).Should().Equal("Dotnet.Base", "Service", "Worker");
    }

    [Fact]
    public void ADatabaseBuiltOnAChangedBaseImage_IsVersionedToo()
    {
        // the docker component versions it - the database is a sql package, a different plugin's kind
        this.ImagesOnABase().Fixture("Versioning/Addons/DatabaseOnBase");

        this._repo.Versioned(["Dotnet.Base"]).Should().Equal("Db", "Dotnet.Base", "Service", "Worker");
    }

    [Fact]
    public void AnApplicationVersionedByItsBase_VersionsWhatReferencesIt()
    {
        // docker versions Service, then dotnet - which runs after it - walks the references from everything changed so far
        this.ImagesOnABase().Fixture("Versioning/Addons/Client");

        this._repo.Versioned(["Dotnet.Base"]).Should().Equal("Client", "Dotnet.Base", "Service", "Worker");
    }

    // ---- entity framework: a database changing versions the data assembly generated from it ---------------------------------------
    // Db -> Data <- Repository <- Web, and Unrelated

    private VersioningRepo DataOnADatabase() => this._repo.Fixture("Versioning/DataOnADatabase");

    [Fact]
    public void AChangedDatabase_VersionsTheDataAssemblyGeneratedFromIt()
    {
        this.DataOnADatabase().Versioned(["Db"], passes: 1).Should().Contain(["Db", "Data"]).And.NotContain("Unrelated");
    }

    [Fact]
    public void AChangedDatabase_ThroughTwoPasses_VersionsEverythingBuiltOnTheDataAssemblyToo()
    {
        // entity framework runs after dotnet in each pass, so the references from Data are only walked in the second
        this.DataOnADatabase().Versioned(["Db"]).Should().Equal("Data", "Db", "Repository", "Web");
    }

    [Fact]
    public void WithOnlyOnePass_WhatIsBuiltOnTheDataAssemblyIsMissed()
    {
        this.DataOnADatabase().Versioned(["Db"], passes: 1).Should().Equal("Data", "Db");
    }

    [Fact]
    public void AChangedDataAssembly_DoesNotVersionItsDatabase()
    {
        this.DataOnADatabase().Versioned(["Data"]).Should().Equal("Data", "Repository", "Web");
    }

    [Fact]
    public void ADatabaseWithADifferentNameThanTheOneAnEfProjectUses_DoesNotVersionIt()
    {
        this.DataOnADatabase().Fixture("Versioning/Addons/OtherDb");

        this._repo.Versioned(["Other.Db"]).Should().Equal("Other.Db");
    }

    // ---- the whole repository at once ---------------------------------------------------------------------------------------------

    [Fact]
    public void ABaseImageAndADatabaseChangingTogether_VersionEverythingDownstreamOfBothOnce()
    {
        // the database is built on the base image as well as being what the data assembly is generated from
        this.ImagesOnABase().Fixture("Versioning/DataOnADatabase")
            .Edit("src/Db/build.toml", t => t.Replace("[docker]\n", "[docker]\nlocalBaseImage = 'dotnet'\n", StringComparison.Ordinal));

        var versioned = this._repo.Versioned(["Dotnet.Base", "Db"]);

        versioned.Should().Equal("Data", "Db", "Dotnet.Base", "Repository", "Service", "Web", "Worker");
        versioned.Should().OnlyHaveUniqueItems();
        versioned.Should().NotContain(["Plain", "Unrelated"]);
    }
}
