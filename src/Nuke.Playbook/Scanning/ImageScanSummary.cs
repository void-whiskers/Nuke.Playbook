namespace Nuke.Playbook.Scanning;

/// <summary>What a scanner found in one image, as the build's pull request comment and its check show it.</summary>
public record ImageScanSummary
{
    /// <summary>The image's name and tag.</summary>
    public required string Image { get; init; }

    /// <summary>The scanner that looked.</summary>
    public required string Scanner { get; init; }

    /// <summary>Every vulnerability it found, once for each package it was found in. Empty when the image is clean, and when the scan is recorded (see <see cref="ForRecord"/>).</summary>
    public IReadOnlyCollection<ImageVulnerability> Vulnerabilities { get; init; } = [];

    /// <summary>How many vulnerabilities there are of each severity, when <see cref="Vulnerabilities"/> does not have them all. Null when it does.</summary>
    public IReadOnlyDictionary<string, int>? SeverityCounts { get; init; }

    /// <summary>True when what was found failed the build (it was at least as serious as <c>DockerScanFailOn</c>).</summary>
    public bool FailedBuild { get; init; }

    /// <summary>Where the vulnerabilities are listed in full: the check the build made for the image. Null when it made none.</summary>
    public string? DetailsLink { get; init; }

    /// <summary>Where the scanner's complete report is: the build's artifacts. Null when it was not kept.</summary>
    public string? ReportLink { get; init; }

    /// <summary>How many vulnerabilities there are of each severity.</summary>
    public IReadOnlyDictionary<string, int> Counts() =>
        this.SeverityCounts ?? this.Vulnerabilities.GroupBy(v => v.Severity, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

    /// <summary>How many vulnerabilities there are.</summary>
    public int Total() => this.Counts().Values.Sum();

    /// <summary>
    /// The scan as it is recorded in the tag the versioning pull request reads: how many there are of each severity and where the full list is, not the list. A tag's
    /// message is a file in the repository, and the list is what the check and the artifacts are for.
    /// </summary>
    public ImageScanSummary ForRecord() => this with { Vulnerabilities = [], SeverityCounts = this.Counts() };
}
