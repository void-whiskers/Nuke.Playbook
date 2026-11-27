using Nuke.Common.Tools.Docker;
using Serilog;

namespace Nuke.Playbook.Docker.Cli.Internal;

/// <summary>Asks the docker CLI whether it can reach a daemon. Asked once per build.</summary>
internal static class DockerAvailability
{
    private static readonly Lazy<bool> _available = new(Probe);

    public static bool IsAvailable => _available.Value;

#pragma warning disable CA1031 // any failure to run the docker CLI (missing tool, daemon down, timeout) means it is not available
    private static bool Probe()
    {
        try
        {
            DockerTasks.Docker("version --format {{.Server.Version}}", timeout: 15_000, logOutput: false, logInvocation: false);
            return true;
        }
        catch (Exception exception)
        {
            Log.Debug("Docker is not available: {reason}", exception.Message);
            return false;
        }
    }
#pragma warning restore CA1031
}
