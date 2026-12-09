using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nuke.Playbook.EndToEnd.Harness;

/// <param name="ExitCode">The build's exit code.</param>
/// <param name="Log">Everything the build wrote to the console, without colour codes.</param>
internal sealed record E2EResult(int ExitCode, string Log)
{
    private static readonly Regex _targetRow = new(
        @"^(?<name>[A-Za-z][A-Za-z0-9]*)\s+(?<status>Succeeded|Skipped|Failed|NotRun|Running|Aborted|Absent|Collective)\b",
        RegexOptions.Multiline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _calculated = new(@"Calculated Build Version: (?<version>\S+) for type (?<type>\w+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>The status of every target in the build's summary table, by target name: <c>Succeeded</c>, <c>Skipped</c>, <c>Failed</c>, <c>NotRun</c>...</summary>
    public IReadOnlyDictionary<string, string> Targets { get; } = _targetRow.Matches(Log)
        .GroupBy(m => m.Groups["name"].Value, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.Last().Groups["status"].Value, StringComparer.Ordinal);

    /// <summary>The targets of the build's summary table in the order the build ran them.</summary>
    public IReadOnlyList<string> TargetOrder { get; } = _targetRow.Matches(Log).Select(m => m.Groups["name"].Value).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>The kind of build Nuke worked out this was (<c>Branch</c>, <c>PullRequest</c>, <c>ReleaseCandidate</c>, <c>Release</c>...), or null when it did not get that far.</summary>
    public string? BuildType => _calculated.Match(this.Log) is { Success: true } match ? match.Groups["type"].Value : null;

    /// <summary>The lines the fakes wrote to say they did a job, e.g. <c>[fake nuget push] Lib.1.1.0.nupkg to https://...</c>.</summary>
    public IReadOnlyCollection<string> FakeWork { get; } = Log.Split('\n').Where(line => line.Contains("[fake ", StringComparison.Ordinal)).Select(line => line.Trim()).ToArray();

    public string StatusOf(string target) => this.Targets.GetValueOrDefault(target, "not in the build");
}
