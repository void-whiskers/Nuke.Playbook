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
    /// it is a table with a row for each image and a column for each severity, with how many there are of it, and under it a collapsed section for each image that has
    /// findings, with a table of them, the worst first (the vulnerability linking to its advisory). Empty (no heading either) when nothing was scanned.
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

        if (scans.All(IsClean))
        {
            sb.AppendLine("### ✅ No vulnerabilities found");
            sb.AppendLine();
            sb.AppendLine(string.Join(", ", scans.Select(s => $"`{s.Image}`").Distinct(StringComparer.Ordinal)) + $" scanned with {string.Join(", ", scans.Select(s => s.Scanner).Distinct(StringComparer.Ordinal))}.");
            return sb.ToString().TrimEnd();
        }

        AppendSummary(sb, scans);
        foreach (var scan in scans.Where(s => !IsClean(s)))
        {
            AppendImage(sb, scan);
        }

        return sb.ToString().TrimEnd();
    }

    private static bool IsClean(ImageScanSummary scan) => scan.Vulnerabilities.Count == 0 && scan.Omitted == 0;

    // one row for each image and a column for each severity, so how bad each image is can be read at a glance; the columns are the severities there are
    private static void AppendSummary(StringBuilder sb, IReadOnlyCollection<ImageScanSummary> scans)
    {
        var severities = _severityOrder.Where(severity => !string.Equals(severity, "Unknown", StringComparison.Ordinal) || scans.Any(s => Counts(s).ContainsKey("Unknown"))).ToArray();
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Image | {string.Join(" | ", severities)} |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| --- |{string.Concat(severities.Select(_ => " ---: |"))}");
        foreach (var scan in scans)
        {
            var counts = Counts(scan);
            var cells = string.Join(" | ", severities.Select(severity => counts.TryGetValue(severity, out var count) && count > 0 ? count.ToString(CultureInfo.InvariantCulture) : "-"));
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {(IsClean(scan) ? "✅" : "⚠️")} `{scan.Image}` | {cells} |");
        }

        sb.AppendLine();
    }

    // an image's vulnerabilities, collapsed: the table of them is the busy part
    private static void AppendImage(StringBuilder sb, ImageScanSummary scan)
    {
        var counts = string.Join(", ", Counts(scan).OrderBy(c => Rank(c.Key)).Select(c => $"{c.Value} {c.Key.ToUpperInvariant()}"));
        sb.AppendLine("<details>");
        sb.AppendLine(CultureInfo.InvariantCulture, $"<summary>⚠️ <code>{scan.Image}</code>: {counts} ({scan.Scanner})</summary>");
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
        sb.AppendLine("</details>");
        sb.AppendLine();
    }

    // how many there are of each severity: recorded when the list is only the worst of them, counted when it is all of them
    private static Dictionary<string, int> Counts(ImageScanSummary scan) =>
        new(scan.SeverityCounts ?? scan.Vulnerabilities.GroupBy(v => v.Severity, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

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
