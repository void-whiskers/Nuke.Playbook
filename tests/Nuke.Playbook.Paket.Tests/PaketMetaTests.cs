using System;
using AwesomeAssertions;
using NSubstitute;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Template;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Tests;

public class PaketMetaTests
{
    private static MetaHarness PaketFile() => new MetaHarness().Fixture("Meta/Paket/PaketFile");

    [Fact]
    public void APaketFile_IsPackedAtTheVersionTheBuildIsAt()
    {
        var file = PaketFile().ParseOne("src/Tools", new PaketComponent()).Only<PaketFile>();
        var builder = Substitute.For<IPaketTemplateBuilder>();
        builder.WithVersion(Arg.Any<Version>()).Returns(builder);
        var version = new VersionSet { Original = Version.Parse("1.0.0"), Updated = Version.Parse("1.1.0") };

        var configured = file.Configuration(file, builder, version);

        configured.Should().BeSameAs(builder);
        builder.Received().WithVersion(version.VersionAtBuildTime);
    }

    [Fact]
    public void APaketFile_BecomesATemplateAndAPackageNamedAfterItsFolder()
    {
        var h = PaketFile();

        var outcome = h.ParseOne("src/Tools", new PaketComponent());

        outcome.HasErrors.Should().BeFalse();
        var file = outcome.Only<PaketFile>();
        file.Description.Should().Be("Tools");
        file.Author.Should().Be("Will");
        file.TemplateType.Should().Be(TemplateType.File);
        file.Files.Should().Equal("bin/*.dll ==> lib");
        file.Dependencies.Should().Equal("Newtonsoft.Json");
        file.Options.Should().Equal("--include-referenced-projects");
        outcome.Only<PaketPackage>().Name.Should().Be("Tools");
    }

    [Theory]
    [InlineData("author = 'Will'\n", "[paket]Author is required for [package]Type=PaketFile")]
    [InlineData("description = 'Tools'\n", "[paket]Description is required for [package]Type=PaketFile")]
    public void APaketFileMissingItsDescriptionOrAuthor_IsAnError(string omitted, string expectedError)
    {
        var h = PaketFile().Edit("src/Tools/build.toml", t => t.Replace(omitted, string.Empty, StringComparison.Ordinal));

        var outcome = h.ParseOne("src/Tools", new PaketComponent());

        outcome.Errors.Should().Equal(expectedError);
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void ABlankDescription_CountsAsMissing()
    {
        var h = PaketFile().Edit("src/Tools/build.toml", t => t.Replace("description = 'Tools'", "description = ' '", StringComparison.Ordinal));

        h.ParseOne("src/Tools", new PaketComponent()).Errors.Should().Equal("[paket]Description is required for [package]Type=PaketFile");
    }

    [Fact]
    public void APackageThatIsNotAPaketFile_IsNotThePaketComponentsToHandle()
    {
        // a library with a [paket] table is packed by the dotnet component, with paket - not made into a template here
        var h = new MetaHarness().Fixture("Meta/Dotnet/LibraryWithPaket");

        h.ParseOne("src/Lib", new PaketComponent()).Actions.Should().BeEmpty();
    }

    [Fact]
    public void AMetaFileWithoutAPaketTable_IsNotThePaketComponentsToHandle()
    {
        // nothing in the build recognising it is caught when the build items are made, not here
        var h = PaketFile().Edit("src/Tools/build.toml", t => t[..t.IndexOf("[paket]", StringComparison.Ordinal)]);

        var outcome = h.ParseOne("src/Tools", new PaketComponent());

        outcome.Errors.Should().BeEmpty();
        outcome.Actions.Should().BeEmpty();
    }
}
