namespace Nuke.Playbook.Deployment;

public record OctopusEnvironmentDeployment
{
    public required string EnvironmentName { get; init; }

    /// <summary>
    /// Link to the specific deployment when <see cref="State"/> is <see cref="OctopusDeploymentState.InProgress"/>
    /// or <see cref="OctopusDeploymentState.Completed"/>. When <see cref="State"/> is
    /// <see cref="OctopusDeploymentState.Pending"/>, this points at the release overview page instead (the
    /// deployment task doesn't exist yet, so there's nothing more specific to link to) - that page lists every
    /// environment's deployment status live once it does appear.
    /// </summary>
    public required string Link { get; init; }

    public OctopusDeploymentState State { get; init; }
}
