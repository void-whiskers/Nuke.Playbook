using System.Globalization;
using System.Text;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Scanning;

internal static class ImageScanSummaryExtensions
{
    // how many of an image's vulnerabilities the comment lists: a pull request comment has a size limit, and the build's output has the rest
    internal const int MostRowsPerImage = 30;

    private static readonly string[] _severityOrder = ["Critical", "High", "Medium", "Low", "Negligible", "Unknown"];

    /// <summary>
    /// Renders a "#### {title}" heading and the result of every scan. When nothing was found anywhere it is a big tick and the images that were scanned. Otherwise
    /// each image with findings has a heading with its counts and a table of the findings, the worst first (the vulnerability linking to its advisory), and the
    /// images that are clean are listed with a tick. Empty (no heading either) when nothing was scanned.
    /// </summary>
    public static string ToMarkdown(this IReadOnlyCollection<ImageScanSummary> scans, string title)
    {
        ArgumentNullException.ThrowIfNull(scans);
        if (scans.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{Markdown.SectionHeading} {title}");
        sb.AppendLine();

        if (scans.All(s => s.Vulnerabilities.Count == 0 && s.Omitted == 0))
        {
            sb.AppendLine("### ✅ No vulnerabilities found");
            sb.AppendLine();
            sb.AppendLine(string.Join(", ", scans.Select(s => $"`{s.Image}`").Distinct(StringComparer.Ordinal)) + $" scanned with {string.Join(", ", scans.Select(s => s.Scanner).Distinct(StringComparer.Ordinal))}.");
            return sb.ToString().TrimEnd();
        }

        foreach (var scan in scans.Where(s => s.Vulnerabilities.Count > 0 || s.Omitted > 0))
        {
            AppendImage(sb, scan);
        }

        foreach (var scan in scans.Where(s => s.Vulnerabilities.Count == 0 && s.Omitted == 0))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"✅ `{scan.Image}`: no vulnerabilities found by {scan.Scanner}");
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    private static void AppendImage(StringBuilder sb, ImageScanSummary scan)
    {
        var counts = string.Join(
            ", ",
            (scan.SeverityCounts ?? scan.Vulnerabilities.GroupBy(v => v.Severity, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase))
            .OrderBy(c => Rank(c.Key)).Select(c => $"{c.Value} {c.Key.ToUpperInvariant()}"));
        sb.AppendLine(CultureInfo.InvariantCulture, $"##### ⚠️ `{scan.Image}`: {counts} ({scan.Scanner})");
        sb.AppendLine();
        sb.AppendLine("| Severity | Vulnerability | Package | Fixed in |");
        sb.AppendLine("| --- | --- | --- | --- |");

        var ordered = scan.Vulnerabilities.OrderBy(v => Rank(v.Severity)).ThenBy(v => v.Id, StringComparer.Ordinal).ThenBy(v => v.Package, StringComparer.Ordinal).ToArray();
        foreach (var vulnerability in ordered.Take(MostRowsPerImage))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {Emoji(vulnerability.Severity)} {vulnerability.Severity} | {Link(vulnerability.Id)} | {vulnerability.Package} {vulnerability.PackageVersion} | {vulnerability.FixedIn ?? "-"} |");
        }

        var more = Math.Max(ordered.Length - MostRowsPerImage, 0) + scan.Omitted;
        if (more > 0)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| | _and {more} more, in the build's output_ | | |");
        }

        sb.AppendLine();
    }

    internal static int Rank(string severity)
    {
        var rank = Array.FindIndex(_severityOrder, s => string.Equals(s, severity, StringComparison.OrdinalIgnoreCase));
        return rank < 0 ? _severityOrder.Length : rank;
    }

    private static string Emoji(string severity) =>
        _severityOrder.ElementAtOrDefault(Rank(severity)) switch
        {
            "Critical" => "🟥",
            "High" => "🟧",
            "Medium" => "🟨",
            "Low" => "🟦",
            _ => "⬜",
        };

    // the advisory a vulnerability's identifier names, where there is a page for it
    private static string Link(string id) =>
        id switch
        {
            _ when id.StartsWith("CVE-", StringComparison.OrdinalIgnoreCase) => $"[{id}](https://nvd.nist.gov/vuln/detail/{id})",
            _ when id.StartsWith("GHSA-", StringComparison.OrdinalIgnoreCase) => $"[{id}](https://github.com/advisories/{id})",
            _ => id,
        };
}
