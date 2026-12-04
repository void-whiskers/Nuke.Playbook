using Nuke.Playbook.Docker.Scanning;

namespace Nuke.Playbook.Docker.Internal;

/// <summary>What the build does with what a scan finds.</summary>
/// <param name="FailOn">The lowest severity that fails the build, or null when findings are only reported.</param>
internal sealed record DockerScanSettings(Severity? FailOn)
{
    /// <summary>Reads the build's setting: none (or nothing) means findings are only reported.</summary>
    public static DockerScanSettings From(string? failOn)
    {
        if (string.IsNullOrWhiteSpace(failOn) || string.Equals(failOn.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            return new DockerScanSettings((Severity?)null);
        }

        if (Enum.TryParse<Severity>(failOn.Trim(), ignoreCase: true, out var severity) && severity != Severity.Unknown)
        {
            return new DockerScanSettings(severity);
        }

        throw new InvalidOperationException(
            $"DockerScanFailOn '{failOn}' is not a severity. Use none, negligible, low, medium, high or critical.");
    }
}
