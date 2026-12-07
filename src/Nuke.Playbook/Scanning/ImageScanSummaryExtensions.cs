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
    /// it is a table with a row for each image, named by its short name, and one column of coloured blocks with how many there are of each severity, and where the full list is (the image's check, and the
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
            sb.AppendLine(string.Join(", ", scans.Select(s => $"`{ShortName(s.Image)}`").Distinct(StringComparer.Ordinal)) + $" scanned with {string.Join(", ", scans.Select(s => s.Scanner).Distinct(StringComparer.Ordinal))}.");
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

        return new ImageScanCheck($"Image scan: {ShortName(scan.Image)}", title, summary, text.ToString().TrimEnd(), conclusion);
    }

    // the name of the image without its registry, organisation and tag (ghcr.io/org/dotnet-base-8:1.2.0-rc.1 is dotnet-base-8): a check's name is shown in a list, the
    // tag is the build's own version, and only the images the build changed are scanned
    internal static string ShortName(string image)
    {
        var name = image;
        var digest = name.IndexOf('@', StringComparison.Ordinal);
        if (digest >= 0)
        {
            name = name[..digest];
        }

        name = name[(name.LastIndexOf('/') + 1)..];
        var tag = name.IndexOf(':', StringComparison.Ordinal);
        return tag >= 0 ? name[..tag] : name;
    }

    // one column of coloured blocks, each with how many there are of a severity and its name, so how bad an image is shows at a glance; an image is only named by its
    // short name, and the row says only what the check and the report do not: a cross when what was found failed the build
    private static void AppendSummary(StringBuilder sb, IReadOnlyCollection<ImageScanSummary> scans)
    {
        var withDetails = scans.Any(s => s.DetailsLink != null);
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Image | Vulnerabilities |{(withDetails ? " |" : string.Empty)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| --- | --- |{(withDetails ? " --- |" : string.Empty)}");
        foreach (var scan in scans)
        {
            var details = withDetails ? $" {(scan.DetailsLink != null ? $"[list]({scan.DetailsLink})" : string.Empty)} |" : string.Empty;
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {(scan.FailedBuild ? "❌ " : string.Empty)}`{ShortName(scan.Image)}` | {Blocks(scan)} |{details}");
        }

        sb.AppendLine();
    }

    private static string Blocks(ImageScanSummary scan)
    {
        var counts = scan.Counts();
        var blocks = _severityOrder
            .Select(severity => (Severity: severity, Count: counts.Where(c => string.Equals(c.Key, severity, StringComparison.OrdinalIgnoreCase)).Sum(c => c.Value)))
            .Where(b => b.Count > 0)
            .Select(b => string.Create(CultureInfo.InvariantCulture, $"{Emoji(b.Severity)} {b.Count} {b.Severity}"));
        return scan.Total() == 0 ? "✅ None" : string.Join(" · ", blocks);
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
            "Negligible" => "⬜",
            _ => "⬛",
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
