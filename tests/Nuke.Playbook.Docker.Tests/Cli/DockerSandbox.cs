using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nuke.Playbook.TestHelpers;

namespace Nuke.Playbook.Docker.Tests.Cli;

/// <summary>
/// What the docker contract tests run against: a throwaway registry on a free loopback port (the daemon allows plain http to loopback
/// registries), a buildx builder that can reach it and can export a registry cache (the default builder cannot), and a docker config
/// folder of its own so a login never touches the real credentials. Docker has to be there: without it this fails, and so do the tests.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit needs a class fixture to be public")]
public sealed class DockerSandbox : IDisposable
{
    private readonly string _builder = $"playbook-test-{Guid.NewGuid():N}";
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly string? _originalBuilder = Environment.GetEnvironmentVariable("BUILDX_BUILDER");
    private readonly string? _originalConfig = Environment.GetEnvironmentVariable("DOCKER_CONFIG");
    private readonly string _registry;
    private readonly string _root = Directory.CreateTempSubdirectory("playbook docker ").FullName;

    public DockerSandbox()
    {
        this.ConfigFolder = Path.Combine(this._root, "config");
        Directory.CreateDirectory(this.ConfigFolder);
        Environment.SetEnvironmentVariable("DOCKER_CONFIG", this.ConfigFolder);

        // the first run on a machine pulls the image: the progress goes to stderr and the id to stdout, and read together the two arrive in either order, so only stdout is read
        // (and the id is still picked out by its shape)
        this._registry = DockerOutput.ContainerId(Docker("run -d --rm -p 127.0.0.1::5000 registry:2", stdoutOnly: true));
        try
        {
            var mapping = LastLine(Docker($"port {this._registry} 5000/tcp"));
            this.Host = $"127.0.0.1:{int.Parse(mapping[(mapping.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture)}";
            this.WaitUntilServing();

            Docker($"buildx create --name {this._builder} --driver docker-container --driver-opt network=host --bootstrap");
            Environment.SetEnvironmentVariable("BUILDX_BUILDER", this._builder);
        }
        catch
        {
            this.Dispose();
            throw;
        }
    }

    /// <summary>The registry's address, e.g. <c>127.0.0.1:49153</c>.</summary>
    public string Host { get; }

    /// <summary>Where the docker CLI keeps its configuration (and so the credentials a login writes) during the tests.</summary>
    public string ConfigFolder { get; }

    public void Dispose()
    {
        // before the environment is put back: buildx keeps its record of the builder in the docker config folder
        Docker($"buildx rm --force {this._builder}", ignoreFailure: true);
        Docker($"rm -f {this._registry}", ignoreFailure: true);
        Environment.SetEnvironmentVariable("BUILDX_BUILDER", this._originalBuilder);
        Environment.SetEnvironmentVariable("DOCKER_CONFIG", this._originalConfig);
        this._client.Dispose();
        Directory.Delete(this._root, recursive: true);
    }

    /// <summary>A folder to build from: <paramref name="dockerfile"/> as <c>Dockerfile</c>, and a <c>hello.txt</c> to copy.</summary>
    public string BuildContext(string name, string dockerfile)
    {
        var folder = Path.Combine(this._root, name);
        Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(Path.Combine(folder, "Dockerfile"), dockerfile);
        System.IO.File.WriteAllText(Path.Combine(folder, "hello.txt"), "hello");
        return folder;
    }

    /// <summary>The tags the registry holds for a repository, or none when it has never been pushed to.</summary>
    public string[] Tags(string repository)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://{this.Host}/v2/{repository}/tags/list");
        using var response = this._client.Send(request);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        using var reader = new StreamReader(response.Content.ReadAsStream());
        var json = reader.ReadToEnd();
        var list = JsonDocument.Parse(json).RootElement.GetProperty("tags");
        var tags = new string[list.GetArrayLength()];
        for (var i = 0; i < tags.Length; i++)
        {
            tags[i] = list[i].GetString() ?? string.Empty;
        }

        Array.Sort(tags, StringComparer.Ordinal);
        return tags;
    }

    /// <summary>
    /// Runs <c>docker</c> and returns its output, failing with it when the command does not succeed. <paramref name="stdoutOnly"/> leaves the error stream
    /// (progress, warnings) out of what is returned, for output that is parsed or compared.
    /// </summary>
    public static string Docker(string arguments, bool ignoreFailure = false, bool stdoutOnly = false)
    {
        // stdout and stderr arrive on different threads, and a StringBuilder is not safe to append to from two of them at once
        var output = new StringBuilder();
        var failureOutput = new StringBuilder();
        var gate = new object();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("docker", arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        process.OutputDataReceived += (_, e) =>
        {
            lock (gate)
            {
                output.AppendLine(e.Data);
                failureOutput.AppendLine(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            lock (gate)
            {
                failureOutput.AppendLine(e.Data);
                if (!stdoutOnly)
                {
                    output.AppendLine(e.Data);
                }
            }
        };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        lock (gate)
        {
            return process.ExitCode == 0 || ignoreFailure
                ? output.ToString()
                : throw new InvalidOperationException($"'docker {arguments}' failed ({process.ExitCode}): {failureOutput}");
        }
    }

    internal static string LastLine(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[^1];

    // `docker run -d` returns once the container exists, not once the registry is serving
    private void WaitUntilServing()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"http://{this.Host}/v2/");
                using var response = this._client.Send(request);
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

            Thread.Sleep(250);
        }
    }
}
