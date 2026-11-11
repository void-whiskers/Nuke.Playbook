namespace Nuke.Playbook.Docker.Internal;

/// <summary>
/// Whether a local build runs docker: whenever docker is available on the machine. A build server is never decided here: it always runs
/// docker.
/// </summary>
internal static class LocalDockerPolicy
{
    public static LocalDockerDecision Decide(bool serverBuild, bool localDockerPush, Func<bool> dockerAvailable)
    {
        ArgumentNullException.ThrowIfNull(dockerAvailable);

        if (serverBuild)
        {
            return default;
        }

        var autoDetected = !localDockerPush;
        return dockerAvailable()
            ? new LocalDockerDecision(true, false, autoDetected)
            : new LocalDockerDecision(false, true, autoDetected);
    }
}
