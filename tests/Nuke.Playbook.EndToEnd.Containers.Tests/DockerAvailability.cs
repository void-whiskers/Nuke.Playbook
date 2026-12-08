using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

/// <summary>
/// Some end-to-end runs start real containers (the sql verification builds Testcontainers directly, with nothing in
/// front of it to fake). Those tests need docker, and say so by failing when it isn't there - a skipped test would let
/// a machine without docker report a green run that proved nothing. Checked once per test run.
/// </summary>
internal static class DockerAvailability
{
    private static readonly Lazy<string?> _problem = new(Check);

    /// <summary>Throws, with what to do about it, when docker cannot be used.</summary>
    public static void Require()
    {
        if (_problem.Value is { } problem)
        {
            throw new InvalidOperationException(problem);
        }
    }

    private static string? Check()
    {
        const string advice = "This test starts real containers, so it needs docker: install it, start the docker daemon and run the tests again.";

        try
        {
            using var process = Process.Start(new ProcessStartInfo("docker", "version --format {{.Server.Version}}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });

            if (process is null)
            {
                return $"{advice} The docker process did not start.";
            }

            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            return process.ExitCode == 0 ? null : $"{advice} 'docker version' failed: {error.Trim()}";
        }
        catch (Win32Exception ex)
        {
            return $"{advice} The docker command was not found: {ex.Message}";
        }
    }
}
