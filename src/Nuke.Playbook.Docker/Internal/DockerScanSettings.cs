using Nuke.Playbook.Docker.Scanning;

namespace Nuke.Playbook.Docker.Internal;

/// <summary>What the build does with what a scan finds.</summary>
/// <param name="FailOn">The lowest severity that fails the build, or null when findings are only reported.</param>
internal sealed record DockerScanSettings(Severity? FailOn)
{
    /// <summary>
    /// The least serious severity whose findings the build's output names one by one: High, or the severity that fails the build when that is lower, so that a build
    /// that fails says which findings failed it.
    /// </summary>
    public Severity ListedFrom => this.FailOn is { } threshold && threshold < Severity.High ? threshold : Severity.High;

    /// <summary>What fails the build when the setting is not given: a critical vulnerability.</summary>
    public const Severity DefaultFailOn = Severity.Critical;

    /// <summary>Reads the build's setting: nothing is <see cref="DefaultFailOn"/>, and <c>none</c> means findings are only reported.</summary>
    public static DockerScanSettings From(string? failOn)
    {
        if (string.IsNullOrWhiteSpace(failOn))
        {
            return new DockerScanSettings(DefaultFailOn);
        }

        if (string.Equals(failOn.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            return new DockerScanSettings((Severity?)null);
        }

        // Enum.TryParse also takes a number ("9") and a list ("low,high"), which name no severity: a threshold nothing reaches would switch the gate off quietly
        var name = failOn.Trim();
        if (name.All(char.IsLetter) && Enum.TryParse<Severity>(name, ignoreCase: true, out var severity) && Enum.IsDefined(severity) && severity != Severity.Unknown)
        {
            return new DockerScanSettings(severity);
        }

        throw new InvalidOperationException(
            $"DockerScanFailOn '{failOn}' is not a severity. Use none, negligible, low, medium, high or critical.");
    }
}
