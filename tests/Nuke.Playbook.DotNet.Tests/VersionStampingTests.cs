using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using AwesomeAssertions;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Internal;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests;

// Writing the version of a build into the project that is compiled: the properties of an sdk style project, the
// AssemblyInfo file of a legacy one. The file registry remembers every edit so a local build can put the files back.
public sealed class VersionStampingTests : IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Version"] = "1.2.3",
        ["AssemblyVersion"] = "1.2.3",
        ["FileVersion"] = "1.2.3.5",
        ["InformationalVersion"] = "1.2.3-rc.5.abc123",
    };

    private readonly IFileRegistry _registry;

    private readonly TempRepository _repo = new();

    public VersionStampingTests()
    {
        this._registry = TestCore.FileRegistry(this._repo.FileSystem);
    }

    public void Dispose()
    {
        this._registry.Dispose();
        this._repo.Dispose();
    }

    private void Stamp(string projectFile) =>
        new DotnetCompilation { ProjectFile = this._repo.Root / projectFile, Versioned = true }.SetVersioningAttributes(this._repo.FileSystem, this._registry, _values);

    private string Property(string projectFile, string name) =>
        XDocument.Parse(this._repo.Read(projectFile)).Root!.Element("PropertyGroup")!.Element(name)!.Value;

    // ---- sdk style projects ---------------------------------------------------------------------------------------------

    [Fact]
    public void AnSdkProject_HasTheVersionPropertiesSetInItsPropertyGroup()
    {
        this._repo.Fixture("DotNet/Versioning/Sdk");

        this.Stamp("src/Lib/Lib.csproj");

        this.Property("src/Lib/Lib.csproj", "Version").Should().Be("1.2.3", "an existing property is replaced");
        this.Property("src/Lib/Lib.csproj", "AssemblyVersion").Should().Be("1.2.3");
        this.Property("src/Lib/Lib.csproj", "FileVersion").Should().Be("1.2.3.5");
        this.Property("src/Lib/Lib.csproj", "InformationalVersion").Should().Be("1.2.3-rc.5.abc123");
        this.Property("src/Lib/Lib.csproj", "TargetFramework").Should().Be("net8.0", "what was there is kept");
    }

    [Fact]
    public void AnSdkProject_IsStampedTwiceWithoutDuplicatingProperties()
    {
        this._repo.Fixture("DotNet/Versioning/Sdk");

        this.Stamp("src/Lib/Lib.csproj");
        this.Stamp("src/Lib/Lib.csproj");

        XDocument.Parse(this._repo.Read("src/Lib/Lib.csproj")).Root!.Element("PropertyGroup")!.Elements("Version").Should().ContainSingle();
    }

    [Fact]
    public void AnSdkProjectWithoutAPropertyGroup_GetsOne()
    {
        this._repo.Fixture("DotNet/Versioning/SdkWithoutPropertyGroup");

        this.Stamp("src/Lib/Lib.csproj");

        this.Property("src/Lib/Lib.csproj", "Version").Should().Be("1.2.3");
    }

    [Fact]
    public void TheEdit_IsPutBackWhenTheRegistryResetsTheChanges()
    {
        this._repo.Fixture("DotNet/Versioning/Sdk");
        var original = this._repo.Read("src/Lib/Lib.csproj");

        this.Stamp("src/Lib/Lib.csproj");
        this._repo.Read("src/Lib/Lib.csproj").Should().NotBe(original);

        this._registry.ResetChanges();
        this._repo.Read("src/Lib/Lib.csproj").Should().Be(original);
    }

    [Fact]
    public void AnSdkProjectWithSeveralPropertyGroups_IsStampedInTheFirst()
    {
        this._repo.Fixture("DotNet/Versioning/SdkWithSeveralPropertyGroups");

        this.Stamp("src/Lib/Lib.csproj");

        this.Property("src/Lib/Lib.csproj", "Version").Should().Be("1.2.3");
        var later = XDocument.Parse(this._repo.Read("src/Lib/Lib.csproj")).Root!.Elements("PropertyGroup").Last();
        later.Elements().Select(e => e.Name.LocalName).Should().Equal("Optimize");
    }

    // ---- legacy projects: the assembly info file --------------------------------------------------------------------------------

    [Fact]
    public void ALegacyCSharpProject_HasItsAssemblyInfoVersionsReplacedAndTheRestKept()
    {
        this._repo.Fixture("DotNet/Versioning/LegacyCsharp");

        this.Stamp("src/Legacy/Legacy.csproj");

        var text = this._repo.Read("src/Legacy/Properties/AssemblyInfo.cs");
        text.Should().Contain("[assembly: AssemblyVersion(\"1.2.3\")]")
            .And.Contain("[assembly: AssemblyFileVersion(\"1.2.3.5\")]")
            .And.Contain("[assembly: AssemblyInformationalVersion(\"1.2.3-rc.5.abc123\")]")
            .And.Contain("[assembly: AssemblyTitle(\"Legacy\")]")
            .And.Contain("[assembly: AssemblyCompany(\"Acme\")]");
    }

    [Fact]
    public void ALegacyCSharpProject_KeepsItsComVisible()
    {
        this._repo.Fixture("DotNet/Versioning/LegacyCsharp");

        this.Stamp("src/Legacy/Legacy.csproj");

        this._repo.Read("src/Legacy/Properties/AssemblyInfo.cs").Should().Contain("[assembly: ComVisible(true)]");
    }

    [Fact]
    public void ALegacyVisualBasicProject_IsStampedInItsVbAssemblyInfo()
    {
        this._repo.Fixture("DotNet/Versioning/LegacyVb");

        this.Stamp("src/Legacy/Legacy.vbproj");

        this._repo.Read("src/Legacy/Properties/AssemblyInfo.vb").Should()
            .Contain("<Assembly: AssemblyVersion(\"1.2.3\")>")
            .And.Contain("<Assembly: AssemblyTitle(\"Legacy\")>");
    }

    [Fact]
    public void TheAssemblyInfoEdit_IsPutBackWhenTheRegistryResetsTheChanges()
    {
        this._repo.Fixture("DotNet/Versioning/LegacyCsharp");
        var original = this._repo.Read("src/Legacy/Properties/AssemblyInfo.cs");

        this.Stamp("src/Legacy/Legacy.csproj");
        this._registry.ResetChanges();

        this._repo.Read("src/Legacy/Properties/AssemblyInfo.cs").Should().Be(original);
    }

    [Fact]
    public void ALegacyProjectWithoutAnAssemblyInfoFile_IsAnError()
    {
        this._repo.Fixture("DotNet/Versioning/LegacyWithoutAssemblyInfo");

        var act = () => this.Stamp("src/Legacy/Legacy.csproj");

        act.Should().Throw<Exception>().WithMessage("Expecting project * to have an assembly info file*");
    }

    [Fact]
    public void ALegacyFsharpProject_IsLeftAlone()
    {
        this._repo.Fixture("DotNet/Versioning/LegacyFsharp");
        var original = this._repo.Read("src/Legacy/Legacy.fsproj");

        this.Stamp("src/Legacy/Legacy.fsproj");

        this._repo.Read("src/Legacy/Legacy.fsproj").Should().Be(original);
    }
}
