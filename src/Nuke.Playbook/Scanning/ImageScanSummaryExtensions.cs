using System.Globalization;
using System.Text;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Scanning;

internal static class ImageScanSummaryExtensions
{
    // what a check holds is limited (65,535 characters of text): a table of the vulnerabilities is cut to fit, and the full report is in the artifacts
    internal const int MostCheckTextCharacters = 60_000;

    private static readonly string[] _severityOrder = ["Critical", "High", "Medium", "Low", "Negligible", "Unknown"];

    /// <summary>
    /// Renders a "#### {title}" heading and the result of every scan. When nothing was found anywhere it is a big tick and the images that were scanned. Otherwise
    /// it is a table with a row for each image and a column for each severity, with how many there are of it, and where the full list is (the image's check, and the
    /// build's artifacts): the list itself is not in the comment, which has a size limit that a long list would pass. Empty (no heading either) when nothing was scanned.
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

        if (scans.All(s => s.Total() == 0))
        {
            sb.AppendLine("### ✅ No vulnerabilities found");
            sb.AppendLine();
            sb.AppendLine(string.Join(", ", scans.Select(s => $"`{s.Image}`").Distinct(StringComparer.Ordinal)) + $" scanned with {string.Join(", ", scans.Select(s => s.Scanner).Distinct(StringComparer.Ordinal))}.");
            return sb.ToString().TrimEnd();
        }

        AppendSummary(sb, scans);
        if (scans.Select(s => s.ReportLink).FirstOrDefault(link => link != null) is { } reportLink)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"The scanners' full reports are in the [artifacts of the run]({reportLink}).");
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>The check made for one image: its title, a summary, and the vulnerabilities as a table, the worst first, as many as fit in what a check can hold.</summary>
    public static ImageScanCheck ToCheck(this ImageScanSummary scan)
    {
        ArgumentNullException.ThrowIfNull(scan);

        var total = scan.Total();
        var conclusion = scan.FailedBuild ? CheckRunConclusion.Failure : total == 0 ? CheckRunConclusion.Success : CheckRunConclusion.Neutral;
        var counts = string.Join(", ", scan.Counts().Where(c => c.Value > 0).OrderBy(c => Rank(c.Key)).Select(c => $"{c.Value} {c.Key.ToUpperInvariant()}"));
        // the mark is the status a check can show: GitHub has green, red and grey for a finished check, and no amber, so what was found but did not fail the build is a
        // grey check with a warning in its title
        var title = scan.FailedBuild ? $"❌ {scan.Scanner}: {total} vulnerabilities, some of them fail the build"
            : total == 0 ? $"✅ {scan.Scanner}: no vulnerabilities"
            : $"⚠️ {scan.Scanner}: {total} vulnerabilities";
        var summary = total == 0 ? $"✅ {scan.Scanner} found no vulnerabilities in `{scan.Image}`." : $"⚠️ `{scan.Image}`: {counts} ({scan.Scanner})";

        var text = new StringBuilder();
        var shown = 0;
        if (scan.Vulnerabilities.Count > 0)
        {
            text.AppendLine("| Severity | Vulnerability | Package | Fixed in |");
            text.AppendLine("| --- | --- | --- | --- |");
            foreach (var vulnerability in scan.Vulnerabilities.OrderBy(v => Rank(v.Severity)).ThenBy(v => v.Id, StringComparer.Ordinal).ThenBy(v => v.Package, StringComparer.Ordinal))
            {
                var row = string.Create(CultureInfo.InvariantCulture, $"| {Emoji(vulnerability.Severity)} {vulnerability.Severity} | {Link(vulnerability.Id)} | {vulnerability.Package} {vulnerability.PackageVersion} | {vulnerability.FixedIn ?? "-"} |");
                if (text.Length + row.Length + 200 > MostCheckTextCharacters)
                {
                    break;
                }

                text.AppendLine(row);
                shown++;
            }

            if (shown < scan.Vulnerabilities.Count)
            {
                text.AppendLine();
                text.AppendLine(CultureInfo.InvariantCulture, $"_{scan.Vulnerabilities.Count - shown} more are in the scanner's full report, in the build's artifacts._");
            }
        }

        return new ImageScanCheck($"Image scan: {scan.Image}", title, summary, text.ToString().TrimEnd(), conclusion);
    }

    private static void AppendSummary(StringBuilder sb, IReadOnlyCollection<ImageScanSummary> scans)
    {
        var severities = _severityOrder.Where(severity => !string.Equals(severity, "Unknown", StringComparison.Ordinal) || scans.Any(s => s.Counts().ContainsKey("Unknown"))).ToArray();
        var withDetails = scans.Any(s => s.DetailsLink != null);
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Image | {string.Join(" | ", severities)} |{(withDetails ? " Details |" : string.Empty)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| --- |{string.Concat(severities.Select(_ => " ---: |"))}{(withDetails ? " --- |" : string.Empty)}");
        foreach (var scan in scans)
        {
            var counts = scan.Counts();
            var cells = string.Join(" | ", severities.Select(severity => counts.TryGetValue(severity, out var count) && count > 0 ? count.ToString(CultureInfo.InvariantCulture) : "-"));
            var details = withDetails ? $" {(scan.DetailsLink != null ? $"[the list]({scan.DetailsLink})" : "-")} |" : string.Empty;
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {(scan.Total() == 0 ? "✅" : "⚠️")} `{scan.Image}` | {cells} |{details}");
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
