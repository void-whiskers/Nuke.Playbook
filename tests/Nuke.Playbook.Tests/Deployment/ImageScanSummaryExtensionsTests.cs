using AwesomeAssertions;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Scanning;

namespace Nuke.Playbook.Tests.Deployment;

// What image scanning looks like in the pull request comment (a big tick, or a table of how many of each severity) and in the check of each image (the list)
public class ImageScanSummaryExtensionsTests
{
    private static ImageScanSummary Clean(string image) => new() { Image = image, Scanner = "Grype" };

    private static ImageScanSummary Found(string image, params ImageVulnerability[] vulnerabilities) => new() { Image = image, Scanner = "Grype", Vulnerabilities = vulnerabilities };

    [Fact]
    public void ToMarkdown_WithNothingScanned_IsEmpty() => Array.Empty<ImageScanSummary>().ToMarkdown("Image Scanning").Should().BeEmpty();

    [Fact]
    public void ToMarkdown_WhenEveryImageIsClean_IsABigTickAndTheImagesThatWereScanned()
    {
        var markdown = new[] { Clean("ghcr.io/org/web:1.1.0-rc.1"), Clean("ghcr.io/org/api:1.1.0-rc.1") }.ToMarkdown("Image Scanning");

        markdown.Should().StartWith("#### Image Scanning").And.Contain("### ✅ No vulnerabilities found")
            .And.Contain("`ghcr.io/org/web:1.1.0-rc.1`").And.Contain("`ghcr.io/org/api:1.1.0-rc.1`").And.Contain("scanned with Grype");
        markdown.Should().NotContain("|", "there is no table when there is nothing to list");
    }

    [Fact]
    public void ToMarkdown_IsATableOfEveryImageAndHowManyOfEachSeverityItHas_WithNoListOfTheVulnerabilities()
    {
        var markdown = new[]
        {
            Found("ghcr.io/org/web:1.1.0-rc.1", new ImageVulnerability("CVE-1", "Critical", "a", "1", null), new ImageVulnerability("CVE-2", "High", "b", "1", null), new ImageVulnerability("CVE-3", "High", "c", "1", null)),
            Found("ghcr.io/org/api:1.1.0-rc.1", new ImageVulnerability("CVE-4", "Low", "d", "1", null)),
            Clean("ghcr.io/org/worker:1.1.0-rc.1"),
        }.ToMarkdown("Image Scanning");

        var lines = markdown.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        lines.Should().Contain("| Image | Critical | High | Medium | Low | Negligible |");
        lines.Should().Contain("| ⚠️ `ghcr.io/org/web:1.1.0-rc.1` | 1 | 2 | - | - | - |");
        lines.Should().Contain("| ⚠️ `ghcr.io/org/api:1.1.0-rc.1` | - | - | - | 1 | - |");
        lines.Should().Contain("| ✅ `ghcr.io/org/worker:1.1.0-rc.1` | - | - | - | - | - |");
        markdown.Should().NotContain("CVE-", "the list is in the check, not in a comment that has a size limit").And.NotContain("<details");
    }

    [Fact]
    public void ToMarkdown_HasAnUnknownColumnOnlyWhenSomethingHasAnUnknownSeverity()
    {
        var without = new[] { Found("a:1", new ImageVulnerability("CVE-1", "High", "a", "1", null)) }.ToMarkdown("Image Scanning");
        var with = new[] { Found("a:1", new ImageVulnerability("X-1", "Unknown", "a", "1", null)) }.ToMarkdown("Image Scanning");

        without.Should().NotContain("| Unknown |");
        with.Should().Contain("| Negligible | Unknown |");
    }

    [Fact]
    public void ToMarkdown_LinksEachImageToItsCheck_AndTheRunToTheArtifactsTheReportsAreIn()
    {
        var markdown = new[]
        {
            Found("a:1", new ImageVulnerability("CVE-1", "High", "a", "1", null)) with { DetailsLink = "https://github.com/o/r/runs/7", ReportLink = "https://github.com/o/r/actions/runs/9#artifacts" },
        }.ToMarkdown("Image Scanning");

        markdown.Should().Contain("| Details |").And.Contain("[the list](https://github.com/o/r/runs/7)")
            .And.Contain("[artifacts of the run](https://github.com/o/r/actions/runs/9#artifacts)");
    }

    [Fact]
    public void ToMarkdown_WithoutALinkToAList_HasNoDetailsColumn() =>
        new[] { Found("a:1", new ImageVulnerability("CVE-1", "High", "a", "1", null)) }.ToMarkdown("Image Scanning").Should().NotContain("Details");

    [Fact]
    public void ForRecord_KeepsHowManyThereAreOfEachSeverityAndTheLinks_NotTheList()
    {
        var scan = Found("a:1", new ImageVulnerability("CVE-1", "High", "a", "1", null), new ImageVulnerability("CVE-2", "High", "b", "1", null), new ImageVulnerability("CVE-3", "Low", "c", "1", null))
            with
        { DetailsLink = "https://x/1", ReportLink = "https://x/2" };

        var recorded = scan.ForRecord();

        recorded.Vulnerabilities.Should().BeEmpty();
        recorded.SeverityCounts.Should().BeEquivalentTo(new Dictionary<string, int>(StringComparer.Ordinal) { ["High"] = 2, ["Low"] = 1 });
        recorded.Total().Should().Be(3);
        recorded.DetailsLink.Should().Be("https://x/1");
        recorded.ReportLink.Should().Be("https://x/2");
        new[] { recorded }.ToMarkdown("Image Scanning").Should().Contain("| ⚠️ `a:1` | - | 2 | - | 1 | - |");
    }

    [Fact]
    public void ForRecord_OfACleanImage_StaysClean() => new[] { Clean("img:1").ForRecord() }.ToMarkdown("Image Scanning").Should().Contain("### ✅ No vulnerabilities found");

    [Fact]
    public void ToCheck_ListsTheVulnerabilitiesWithTheWorstFirst_LinkedToTheirAdvisories()
    {
        var check = Found(
            "ghcr.io/org/web:1.1.0-rc.1",
            new ImageVulnerability("CVE-2026-2", "Low", "zlib", "1.2.1", null),
            new ImageVulnerability("CVE-2026-1", "Critical", "openssl", "3.0.1", "3.0.2"),
            new ImageVulnerability("GHSA-abcd-1234", "High", "Newtonsoft.Json", "12.0.1", "13.0.1")).ToCheck();

        check.Name.Should().Be("Image scan: ghcr.io/org/web:1.1.0-rc.1");
        check.Title.Should().Be("⚠️ Grype: 3 vulnerabilities", "a warning, as GitHub has no amber for a finished check");
        check.Summary.Should().Contain("1 CRITICAL, 1 HIGH, 1 LOW");
        check.Conclusion.Should().Be(CheckRunConclusion.Neutral, "what is found is reported; the build is only failed when it was told which severity does that");
        check.Text.Should().Contain("| 🟥 Critical | [CVE-2026-1](https://nvd.nist.gov/vuln/detail/CVE-2026-1) | openssl 3.0.1 | 3.0.2 |");
        check.Text.Should().Contain("| 🟧 High | [GHSA-abcd-1234](https://github.com/advisories/GHSA-abcd-1234) | Newtonsoft.Json 12.0.1 | 13.0.1 |");
        check.Text.Should().Contain("| 🟦 Low | [CVE-2026-2](https://nvd.nist.gov/vuln/detail/CVE-2026-2) | zlib 1.2.1 | - |");
        check.Text.IndexOf("Critical |", StringComparison.Ordinal).Should().BeLessThan(check.Text.IndexOf("High |", StringComparison.Ordinal));
        check.Text.IndexOf("High |", StringComparison.Ordinal).Should().BeLessThan(check.Text.IndexOf("Low |", StringComparison.Ordinal));
    }

    [Fact]
    public void ToCheck_OfACleanImage_PassesWithATick()
    {
        var check = Clean("img:1").ToCheck();

        check.Conclusion.Should().Be(CheckRunConclusion.Success);
        check.Title.Should().Be("✅ Grype: no vulnerabilities");
        check.Summary.Should().StartWith("✅");
        check.Text.Should().BeEmpty();
    }

    [Fact]
    public void ToCheck_WhenWhatWasFoundFailedTheBuild_Fails_RedWithACross()
    {
        var check = (Found("img:1", new ImageVulnerability("CVE-1", "Critical", "a", "1", null)) with { FailedBuild = true }).ToCheck();

        check.Conclusion.Should().Be(CheckRunConclusion.Failure);
        check.Title.Should().StartWith("❌");
    }

    [Fact]
    public void ToCheck_ListsAsManyAsFitInWhatACheckCanHold_AndSaysWhereTheRestAre()
    {
        var many = Enumerable.Range(1, 2000).Select(i => new ImageVulnerability($"CVE-2026-{i:00000}", "Medium", $"package-with-a-long-name-{i}", "1.2.3-ubuntu1", "1.2.4-ubuntu1")).ToArray();

        var check = Found("img:1", many).ToCheck();

        check.Text.Length.Should().BeLessThan(65_535, "a check's text has that limit");
        check.Text.Should().Contain("more are in the scanner's full report");
        check.Summary.Should().Contain("2000 MEDIUM", "the summary counts all of them");
    }
}
