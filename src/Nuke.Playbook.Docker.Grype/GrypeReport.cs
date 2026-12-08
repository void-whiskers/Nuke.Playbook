using System.Text.Json;
using Nuke.Playbook.Docker.Scanning;
using Nuke.Playbook.Exceptions;

namespace Nuke.Playbook.Docker.Grype;

/// <summary>Reads what Grype reports of an image (<c>--output json</c>).</summary>
internal static class GrypeReport
{
    public static IReadOnlyCollection<ScanFinding> Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("matches", out var matches) || matches.ValueKind != JsonValueKind.Array)
        {
            throw new BuildConfigurationException("Grype's report has no list of matches, so what it found is not known.");
        }

        return matches.EnumerateArray().Select(ToFinding).ToArray();
    }

    private static ScanFinding ToFinding(JsonElement match)
    {
        var vulnerability = match.GetProperty("vulnerability");
        var artifact = match.GetProperty("artifact");
        return new ScanFinding(
            vulnerability.GetProperty("id").GetString() ?? "unknown",
            ToSeverity(vulnerability.TryGetProperty("severity", out var severity) ? severity.GetString() : null),
            artifact.GetProperty("name").GetString() ?? "unknown",
            artifact.GetProperty("version").GetString() ?? "unknown",
            FixedIn(vulnerability));
    }

    private static string? FixedIn(JsonElement vulnerability)
    {
        if (vulnerability.TryGetProperty("fix", out var fix) && fix.TryGetProperty("versions", out var versions) && versions.ValueKind == JsonValueKind.Array)
        {
            var fixes = versions.EnumerateArray().Select(v => v.GetString()).Where(v => !string.IsNullOrEmpty(v)).ToArray();
            return fixes.Length == 0 ? null : string.Join(", ", fixes);
        }

        return null;
    }

    private static Severity ToSeverity(string? severity) =>
        Enum.TryParse<Severity>(severity, ignoreCase: true, out var parsed) ? parsed : Severity.Unknown;
}
