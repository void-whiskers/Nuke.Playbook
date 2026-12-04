using AwesomeAssertions;
using Nuke.Playbook.Scanning;

namespace Nuke.Playbook.Tests.Deployment;

// What image scanning looks like in the pull request comment: a big tick, or the vulnerabilities, the worst first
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
    public void ToMarkdown_ListsTheVulnerabilitiesOfAnImageWithTheWorstFirst_LinkedToTheirAdvisories()
    {
        var markdown = new[]
        {
            Found(
                "ghcr.io/org/web:1.1.0-rc.1",
                new ImageVulnerability("CVE-2026-2", "Low", "zlib", "1.2.1", null),
                new ImageVulnerability("CVE-2026-1", "Critical", "openssl", "3.0.1", "3.0.2"),
                new ImageVulnerability("GHSA-abcd-1234", "High", "Newtonsoft.Json", "12.0.1", "13.0.1")),
        }.ToMarkdown("Image Scanning");

        markdown.Should().Contain("<summary>⚠️ <code>ghcr.io/org/web:1.1.0-rc.1</code>: 1 CRITICAL, 1 HIGH, 1 LOW (Grype)</summary>");
        markdown.Should().Contain("| 🟥 Critical | [CVE-2026-1](https://nvd.nist.gov/vuln/detail/CVE-2026-1) | openssl 3.0.1 | 3.0.2 |");
        markdown.Should().Contain("| 🟧 High | [GHSA-abcd-1234](https://github.com/advisories/GHSA-abcd-1234) | Newtonsoft.Json 12.0.1 | 13.0.1 |");
        markdown.Should().Contain("| 🟦 Low | [CVE-2026-2](https://nvd.nist.gov/vuln/detail/CVE-2026-2) | zlib 1.2.1 | - |");
        markdown.IndexOf("Critical |", StringComparison.Ordinal).Should().BeLessThan(markdown.IndexOf("High |", StringComparison.Ordinal));
        markdown.IndexOf("High |", StringComparison.Ordinal).Should().BeLessThan(markdown.IndexOf("Low |", StringComparison.Ordinal));
    }

    [Fact]
    public void ToMarkdown_WhenOneImageIsCleanAndAnotherIsNot_ListsTheCleanOneWithATick()
    {
        var markdown = new[] { Clean("ghcr.io/org/api:1.1.0-rc.1"), Found("ghcr.io/org/web:1.1.0-rc.1", new ImageVulnerability("CVE-2026-1", "High", "openssl", "3.0.1", null)) }
            .ToMarkdown("Image Scanning");

        markdown.Should().Contain("| ✅ `ghcr.io/org/api:1.1.0-rc.1` | - | - | - | - | - |").And.NotContain("### ✅ No vulnerabilities found");
        markdown.Should().NotContain("<code>ghcr.io/org/api", "a clean image has nothing to open");
    }

    [Fact]
    public void ToMarkdown_StartsWithATableOfEveryImageAndHowManyOfEachSeverityItHas_ThenACollapsedSectionForEachImageWithFindings()
    {
        var markdown = new[]
        {
            Found("ghcr.io/org/web:1.1.0-rc.1", new ImageVulnerability("CVE-1", "Critical", "a", "1", null), new ImageVulnerability("CVE-2", "High", "b", "1", null), new ImageVulnerability("CVE-3", "High", "c", "1", null)),
            Found("ghcr.io/org/api:1.1.0-rc.1", new ImageVulnerability("CVE-4", "Low", "d", "1", null)),
        }.ToMarkdown("Image Scanning");

        var lines = markdown.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        lines.Should().Contain("| Image | Critical | High | Medium | Low | Negligible |");
        lines.Should().Contain("| ⚠️ `ghcr.io/org/web:1.1.0-rc.1` | 1 | 2 | - | - | - |");
        lines.Should().Contain("| ⚠️ `ghcr.io/org/api:1.1.0-rc.1` | - | - | - | 1 | - |");
        lines.Count(l => string.Equals(l, "<details>", StringComparison.Ordinal)).Should().Be(2, "one collapsed section for each image with findings");
        markdown.Should().NotContain("<details open>");
        markdown.IndexOf("| Image |", StringComparison.Ordinal).Should().BeLessThan(markdown.IndexOf("<details>", StringComparison.Ordinal), "the summary comes first");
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
    public void ToMarkdown_ListsOnlyTheWorstOfAnImageWithManyVulnerabilities_AndSaysHowManyWereLeftOut()
    {
        var many = Enumerable.Range(1, ImageScanSummaryExtensions.MostRowsPerImage + 5).Select(i => new ImageVulnerability($"CVE-2026-{i:0000}", "Medium", $"pkg{i}", "1", null)).ToArray();

        var markdown = new[] { Found("ghcr.io/org/web:1.1.0-rc.1", many) }.ToMarkdown("Image Scanning");

        markdown.Split('\n').Count(line => line.StartsWith("| 🟨", StringComparison.Ordinal)).Should().Be(ImageScanSummaryExtensions.MostRowsPerImage);
        markdown.Should().Contain("and 5 more");
    }

    [Fact]
    public void ToMarkdown_ASeverityItDoesNotKnow_IsListedLast()
    {
        var markdown = new[] { Found("img:1", new ImageVulnerability("X-1", "Weird", "p", "1", null), new ImageVulnerability("CVE-2026-1", "Negligible", "q", "1", null)) }.ToMarkdown("Image Scanning");

        markdown.IndexOf("Negligible |", StringComparison.Ordinal).Should().BeLessThan(markdown.IndexOf("Weird |", StringComparison.Ordinal));
    }

    [Fact]
    public void ForRecord_KeepsTheWorstOfAnImagesVulnerabilities_AndHowManyThereAreOfEachSeverity()
    {
        var many = Enumerable.Range(1, ImageScanSummaryExtensions.MostRowsPerImage + 10)
            .Select(i => new ImageVulnerability($"CVE-2026-{i:0000}", i <= 2 ? "Critical" : "Low", $"pkg{i}", "1", null)).ToArray();

        var recorded = Found("img:1", many).ForRecord();

        recorded.Vulnerabilities.Should().HaveCount(ImageScanSummaryExtensions.MostRowsPerImage);
        recorded.Vulnerabilities.Take(2).Should().OnlyContain(v => v.Severity == "Critical", "the worst are the ones kept");
        recorded.Omitted.Should().Be(10);
        recorded.SeverityCounts.Should().BeEquivalentTo(new Dictionary<string, int>(StringComparer.Ordinal) { ["Critical"] = 2, ["Low"] = ImageScanSummaryExtensions.MostRowsPerImage + 8 });
    }

    [Fact]
    public void ToMarkdown_OfARecordedScan_SaysHowManyThereAreOfEachSeverityAndHowManyAreNotListed()
    {
        var many = Enumerable.Range(1, ImageScanSummaryExtensions.MostRowsPerImage + 10).Select(i => new ImageVulnerability($"CVE-2026-{i:0000}", "Medium", $"pkg{i}", "1", null)).ToArray();

        var markdown = new[] { Found("ghcr.io/org/web:1.1.0-rc.1", many).ForRecord() }.ToMarkdown("Image Scanning");

        markdown.Should().Contain($"{ImageScanSummaryExtensions.MostRowsPerImage + 10} MEDIUM").And.Contain("and 10 more");
    }

    [Fact]
    public void ForRecord_OfACleanImage_StaysClean() => new[] { Clean("img:1").ForRecord() }.ToMarkdown("Image Scanning").Should().Contain("### ✅ No vulnerabilities found");
}
