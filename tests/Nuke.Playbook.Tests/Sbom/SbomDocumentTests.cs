using AwesomeAssertions;
using Nuke.Playbook.Sbom;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Sbom;

// A package is promoted by changing its candidate version to its release version, so the bill of materials made with it is changed the same way.
public class SbomDocumentTests
{
    private static readonly Dictionary<string, (Version Rc, Version Release)> _promotions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Shared"] = (Version.Parse("1.2.0-rc.1"), Version.Parse("1.2.0")),
    };

    private const string Document = """
        {"metadata":{"component":{"type":"library","bom-ref":"pkg:nuget/Shared@1.2.0-rc.1","name":"Shared","version":"1.2.0-rc.1","purl":"pkg:nuget/Shared@1.2.0-rc.1"}},
         "components":[{"name":"Newtonsoft.Json","version":"13.0.1","purl":"pkg:nuget/Newtonsoft.Json@13.0.1"},{"name":"Other","version":"1.2.0-rc.1"}],
         "dependencies":[{"ref":"pkg:nuget/Shared@1.2.0-rc.1","dependsOn":["pkg:nuget/Newtonsoft.Json@13.0.1"]}]}
        """;

    [Fact]
    public void Normalise_WritesTheToolsAsTheListEveryVersionOfTheFormatHas_AndIndentsTheDocument()
    {
        const string oneLine = """{"metadata":{"tools":{"components":[{"type":"application","author":"anchore","name":"syft","version":"1.0"},{"type":"application","authors":[{"name":"CycloneDX"}],"name":"CycloneDX module for .NET","version":"6.0"},{"type":"application","group":"aquasecurity","name":"trivy","version":"0.5"}]}},"components":[{"name":"S\u00f6ren"}]}""";

        var normalised = SbomDocument.Normalise(oneLine);

        var tools = System.Text.Json.Nodes.JsonNode.Parse(normalised)!["metadata"]!["tools"]!.AsArray();
        tools.Select(t => $"{t!["vendor"]}/{t["name"]}/{t["version"]}").Should().Equal("anchore/syft/1.0", "CycloneDX/CycloneDX module for .NET/6.0", "aquasecurity/trivy/0.5");
        normalised.Should().Contain("\n").And.Contain("Sören", "characters are written as they are, not escaped");
    }

    [Fact]
    public void Normalise_ADocumentWithoutTools_IsOnlyIndented()
    {
        SbomDocument.Normalise("""{"components":[]}""").Should().Contain("\"components\": []");
    }

    [Fact]
    public void Promote_ChangesTheCandidateVersionOfAPromotedPackage_InItsComponentItsReferencesAndTheDependencyGraph()
    {
        var promoted = SbomDocument.Promote(Document, _promotions);

        promoted.Should().Contain("\"version\": \"1.2.0\"").And.Contain("pkg:nuget/Shared@1.2.0\"").And.NotContain("Shared@1.2.0-rc.1");
        promoted.Should().Contain("\"ref\": \"pkg:nuget/Shared@1.2.0\"");
    }

    [Fact]
    public void Promote_LeavesEverythingElseAlone_EvenAnotherPackageAtTheSameCandidateVersion()
    {
        var promoted = SbomDocument.Promote(Document, _promotions);

        promoted.Should().Contain("pkg:nuget/Newtonsoft.Json@13.0.1").And.Contain("\"version\": \"13.0.1\"");
        promoted.Should().Contain("\"name\": \"Other\"").And.Contain("\"version\": \"1.2.0-rc.1\"", "it is not a package that is being promoted");
    }

    [Fact]
    public void Promote_ChangesAnImagesVersion_ByItsName()
    {
        var image = new Dictionary<string, (Version Rc, Version Release)>(StringComparer.OrdinalIgnoreCase)
        {
            ["ghcr.io/org/web"] = (Version.Parse("1.2.0-rc.3"), Version.Parse("1.2.0")),
        };

        var promoted = SbomDocument.Promote("""{"metadata":{"component":{"type":"container","name":"ghcr.io/org/web","version":"1.2.0-rc.3"}}}""", image);

        promoted.Should().Contain("\"version\": \"1.2.0\"").And.NotContain("-rc.");
    }

    [Fact]
    public void FileName_NamesTheKindAsWellAsTheFolder_AndReplacesWhatAFileNameCannotHold()
    {
        SbomFiles.FileName("Lib", SbomKind.DotNet).Should().Be("Lib.dotnet.cdx.json");
        SbomFiles.FileName("org/web:latest", SbomKind.Docker).Should().Be("org_web_latest.docker.cdx.json");
    }
}
