namespace Nuke.Playbook.Deployment;

public record OctopusReleaseSummary
{
    public required string ProjectName { get; init; }

    /// <summary>Octopus space this project/release lives in - needed to re-resolve it later (e.g. to refresh <see cref="Deployments"/> during promotion).</summary>
    public required string Space { get; init; }

    /// <summary>Link to the project in the Octopus portal. Null when the project couldn't be found.</summary>
    public string? ProjectLink { get; init; }

    /// <summary>Null when a version was never determined (e.g. the Octopus project couldn't be found).</summary>
    public string? Version { get; init; }

    /// <summary>False when the release wasn't created - see <see cref="FailureReason"/> for why.</summary>
    public bool Succeeded { get; init; } = true;

    /// <summary>Link to the created release in the Octopus portal. Null when <see cref="Succeeded"/> is false.</summary>
    public string? ReleaseLink { get; init; }

    /// <summary>Artifacts (packages) included in this release, with the version and Octopus package reference name used for each. Empty when <see cref="Succeeded"/> is false.</summary>
    public IReadOnlyCollection<OctopusReleaseArtifact> Artifacts { get; init; } = [];

    /// <summary>Why the release wasn't created (project not found, already exists, or an API error). Null when <see cref="Succeeded"/> is true.</summary>
    public string? FailureReason { get; init; }

    /// <summary>
    /// Environment requested via a PR "deploy:{environment}" label, resolved at release-creation time for later
    /// use once automatic deployment-from-label is implemented. Null if no matching label was present, or the
    /// release wasn't created.
    /// </summary>
    public string? RequestedDeploymentEnvironment { get; init; }

    /// <summary>The environments this release's channel lifecycle auto-deploys to. Empty when <see cref="Succeeded"/> is false, or nothing is set to auto-deploy.</summary>
    public IReadOnlyCollection<OctopusEnvironmentDeployment> Deployments { get; init; } = [];
}
