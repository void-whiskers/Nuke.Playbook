namespace Nuke.Playbook.Scanning;

/// <summary>What a scanner found in one image, as the build's pull request comment shows it.</summary>
public record ImageScanSummary
{
    /// <summary>The image's name and tag.</summary>
    public required string Image { get; init; }

    /// <summary>The scanner that looked.</summary>
    public required string Scanner { get; init; }

    /// <summary>Every vulnerability it found, once for each package it was found in. Empty when the image is clean.</summary>
    public IReadOnlyCollection<ImageVulnerability> Vulnerabilities { get; init; } = [];

    /// <summary>How many vulnerabilities there are of each severity, when <see cref="Vulnerabilities"/> is only the worst of them (see <see cref="ForRecord"/>). Null when it is all of them.</summary>
    public IReadOnlyDictionary<string, int>? SeverityCounts { get; init; }

    /// <summary>How many vulnerabilities were found that <see cref="Vulnerabilities"/> does not list.</summary>
    public int Omitted { get; init; }

    /// <summary>
    /// The scan as it is recorded in a tag for the versioning pull request to show: the most serious vulnerabilities, and how many there are of each severity.
    /// A tag's message is passed to git on its command line, which has a limit, and the comment only lists so many of them anyway.
    /// </summary>
    public ImageScanSummary ForRecord()
    {
        var worst = this.Vulnerabilities.OrderBy(v => ImageScanSummaryExtensions.Rank(v.Severity)).ThenBy(v => v.Id, StringComparer.Ordinal).ThenBy(v => v.Package, StringComparer.Ordinal)
            .Take(ImageScanSummaryExtensions.MostRowsPerImage).ToArray();
        return this with
        {
            Vulnerabilities = worst,
            SeverityCounts = this.SeverityCounts ?? this.Vulnerabilities.GroupBy(v => v.Severity, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase),
            Omitted = this.Omitted + this.Vulnerabilities.Count - worst.Length,
        };
    }
}
