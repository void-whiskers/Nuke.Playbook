using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Octopus;

/// <summary>
/// Replaces the mutable static state on OctopusContext (token/url). Only registered when Octopus is
/// actually active (IsServerBuild || LocalOctopus) - see IOctopusSettingsProvider for the always-
/// registered lazy wrapper every other Octopus service is built against.
/// </summary>
internal sealed record OctopusSettings
{
    public required string OctopusToken { get; init; }

    [SuppressMessage("Design", "CA1056", Justification = "The server url is a build parameter that is only ever concatenated into api urls as text")]
    public required string OctopusUrl { get; init; }
}
