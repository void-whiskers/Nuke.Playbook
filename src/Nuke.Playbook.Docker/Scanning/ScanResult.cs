namespace Nuke.Playbook.Docker.Scanning;

/// <summary>What a scanner found in one image.</summary>
/// <param name="Scanner">The scanner's name.</param>
/// <param name="Image">The image's name and tag.</param>
/// <param name="Findings">Every vulnerability found, once for each package it was found in.</param>
public sealed record ScanResult(string Scanner, string Image, IReadOnlyCollection<ScanFinding> Findings)
{
    /// <summary>The scanner's own complete report, as it wrote it (JSON), which the build keeps as an artifact. Null when the scanner has none beyond <see cref="Findings"/>.</summary>
    public string? Report { get; init; }

    /// <summary>How many findings are at least as serious as <paramref name="severity"/>.</summary>
    public int Count(Severity severity) => this.Findings.Count(f => f.Severity >= severity);

    /// <summary>
    /// How many findings are at least as serious as <paramref name="severity"/> and have a fix, a version that is not affected. These are the ones that fail a build: a
    /// vulnerability nothing can be done about yet is reported, and does not stop a build from shipping what it can do nothing about.
    /// </summary>
    public int CountFixable(Severity severity) => this.Findings.Count(f => f.Severity >= severity && !string.IsNullOrWhiteSpace(f.FixedIn));
}
