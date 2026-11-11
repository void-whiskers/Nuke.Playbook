namespace Nuke.Playbook.Deployment;

public enum OctopusDeploymentState
{
    /// <summary>Octopus hadn't created the deployment task yet by the time we gave up waiting for it.</summary>
    Pending,

    /// <summary>The deployment task exists and is queued, executing, or cancelling.</summary>
    InProgress,

    /// <summary>The deployment task has reached a terminal state (success, failed, canceled, or timed out).</summary>
    Completed,
    Failed
}
