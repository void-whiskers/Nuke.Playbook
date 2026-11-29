using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nuke.Playbook.TestHelpers;

/// <summary>Reading what the docker CLI prints.</summary>
public static class DockerOutput
{
    private static readonly Regex _containerId = new("^[0-9a-f]{64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// The container id <c>docker run -d</c> prints. The first run on a machine pulls the image, and what the pull prints ("Status: Downloaded newer image for ...")
    /// comes before the id or after it, depending on the docker version and on which stream is read first, so the id is found by what it looks like.
    /// </summary>
    public static string ContainerId(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        return output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(line => _containerId.IsMatch(line))
            ?? throw new InvalidOperationException($"No container id in the output of docker run: {output}");
    }
}
