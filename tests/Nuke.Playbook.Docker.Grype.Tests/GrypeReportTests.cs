using System;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.Exceptions;
using Xunit;

namespace Nuke.Playbook.Docker.Grype.Tests;

// What Grype's JSON report says is read into findings
public class GrypeReportTests
{
    // trimmed from a real report: the fields that are read, in the shape Grype writes them
    private const string Report = """
        {
          "matches": [
            {"vulnerability": {"id": "CVE-2026-1", "severity": "Critical", "fix": {"versions": ["3.0.2", "3.1.0"], "state": "fixed"}},
             "relatedVulnerabilities": [{"id": "CVE-2026-1", "severity": "High"}],
             "artifact": {"name": "openssl", "version": "3.0.1", "type": "deb"}},
            {"vulnerability": {"id": "CVE-2026-2", "severity": "Medium", "fix": {"versions": [], "state": "not-fixed"}},
             "artifact": {"name": "zlib", "version": "1.2.1", "type": "deb"}},
            {"vulnerability": {"id": "CVE-2026-3", "severity": "Negligible"}, "artifact": {"name": "tar", "version": "1.34"}},
            {"vulnerability": {"id": "GHSA-x", "severity": "Unknown", "fix": {"versions": null, "state": "unknown"}}, "artifact": {"name": "Newtonsoft.Json", "version": "12.0.1"}}
          ],
          "source": {"type": "image"}, "distro": {"name": "ubuntu"}, "descriptor": {"name": "grype"}
        }
        """;

    [Fact]
    public void Parse_ReadsEachMatchAsAFinding_WithTheSeverityGrypeGivesIt()
    {
        var findings = GrypeReport.Parse(Report);

        findings.Select(f => (f.Id, f.Severity, f.Package, f.PackageVersion)).Should().Equal(
            ("CVE-2026-1", Severity.Critical, "openssl", "3.0.1"),
            ("CVE-2026-2", Severity.Medium, "zlib", "1.2.1"),
            ("CVE-2026-3", Severity.Negligible, "tar", "1.34"),
            ("GHSA-x", Severity.Unknown, "Newtonsoft.Json", "12.0.1"));
    }

    [Fact]
    public void Parse_TakesTheSeverityGrypeGivesTheMatch_NotThatOfARelatedVulnerabilityItAlsoLists() =>
        GrypeReport.Parse(Report).First().Severity.Should().Be(Severity.Critical);

    [Fact]
    public void Parse_GivesTheVersionsThatFixIt_OrNothingWhenThereAreNone()
    {
        var findings = GrypeReport.Parse(Report).ToDictionary(f => f.Id, f => f.FixedIn, StringComparer.Ordinal);

        findings["CVE-2026-1"].Should().Be("3.0.2, 3.1.0");
        findings["CVE-2026-2"].Should().BeNull();
        findings["CVE-2026-3"].Should().BeNull();
        findings["GHSA-x"].Should().BeNull();
    }

    [Fact]
    public void Parse_AnImageWithNothingFound_IsNoFindings() => GrypeReport.Parse("""{"matches": []}""").Should().BeEmpty();

    [Theory]
    [InlineData("""{"source": {}}""")]
    [InlineData("""{"matches": null}""")]
    public void Parse_AReportWithNoListOfMatches_FailsRatherThanSayingNothingWasFound(string json)
    {
        var act = () => GrypeReport.Parse(json);

        act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("matches");
    }

    [Fact]
    public void Parse_NothingAtAll_Fails()
    {
        var act = () => GrypeReport.Parse(string.Empty);

        act.Should().Throw<ArgumentException>();
    }
}
