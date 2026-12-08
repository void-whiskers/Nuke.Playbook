using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Nuke.Playbook.TestHelpers;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

/// <summary>
/// A throwaway docker registry on a free local port. The sql verification starts by pulling the previous production
/// image, and only treats a registry answering "manifest unknown" as a brand new image - so a test that has never
/// published anything needs a registry that answers the way a real one does. The docker daemon allows plain http to
/// loopback registries.
/// </summary>
internal sealed class LocalDockerRegistry : IDisposable
{
    private readonly string _containerId;

    private LocalDockerRegistry(string containerId, int port)
    {
        this._containerId = containerId;
        this.Host = $"127.0.0.1:{port}";
    }

    /// <summary>The registry's address, e.g. <c>127.0.0.1:49153</c>.</summary>
    public string Host { get; }

    public void Dispose()
    {
        Docker($"rm -f {this._containerId}");
        this.RemoveImages();
    }

    public static LocalDockerRegistry Start()
    {
        var containerId = DockerOutput.ContainerId(Docker("run -d --rm -p 127.0.0.1::5000 registry:2"));

        try
        {
            // e.g. "127.0.0.1:49153"
            var mapping = Docker($"port {containerId} 5000/tcp").Trim().Split('\n')[0];
            var registry = new LocalDockerRegistry(containerId, int.Parse(mapping[(mapping.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture));
            registry.WaitUntilListening();
            return registry;
        }
        catch
        {
            Docker($"rm -f {containerId}");
            throw;
        }
    }

    // `docker run -d` returns once the container exists, not once the registry is serving - a build that reaches its first
    // pull straight away would be refused
    private void WaitUntilListening()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"http://{this.Host}/v2/");
                using var response = client.Send(request);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // not listening yet
            }
            catch (TaskCanceledException)
            {
                // not answering yet
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new InvalidOperationException($"The registry at {this.Host} did not start serving within 30 seconds.");
            }

            Thread.Sleep(200);
        }
    }

    /// <summary>
    /// Empties the registry and removes the images the builds tagged against it, so the next test starts as the first did.
    /// </summary>
    public void Reset()
    {
        Docker($"exec {this._containerId} sh -c \"rm -rf /var/lib/registry/*\"");
        this.RemoveImages();
    }

    // the builds tag their images against this registry's address
    private void RemoveImages()
    {
        var images = Docker("images --format {{.Repository}}:{{.Tag}}")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(image => image.StartsWith($"{this.Host}/", StringComparison.Ordinal))
            .ToArray();

        if (images.Length > 0)
        {
            Docker($"rmi --force {string.Join(' ', images)}");
        }
    }

    private static string Docker(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("docker", arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException("The docker process did not start.");

        // read both streams before waiting, so a full pipe can't stall the process
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return process.ExitCode == 0
            ? output
            : throw new InvalidOperationException($"'docker {arguments}' failed: {error.Trim()}");
    }
}
