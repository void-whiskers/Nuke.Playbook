using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

/// <summary>
/// A throwaway NuGet v3 feed (BaGetter) on a free local port, for the real package download to run against. Anonymous: it
/// accepts any api key to push and any credentials to read. The image is pinned by digest so the feed does not change under the tests.
/// </summary>
internal sealed class LocalNugetFeed : IDisposable
{
    private const string Image = "bagetter/bagetter@sha256:ed12b9450c7fe97df7d18b0ade1e7737abbfc865807e0ff7d5f3535860266241";
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly string _containerId;

    private LocalNugetFeed(string containerId, int port)
    {
        this._containerId = containerId;
        this.Host = $"http://127.0.0.1:{port}";
    }

    /// <summary>The feed's address, e.g. <c>http://127.0.0.1:49153</c>.</summary>
    public string Host { get; }

    /// <summary>The feed's v3 service index - what the build is configured with as its NugetFeed.</summary>
    public string FeedUrl => $"{this.Host}/v3/index.json";

    public void Dispose()
    {
        this._client.Dispose();
        Docker($"rm -f {this._containerId}");
    }

    public static LocalNugetFeed Start()
    {
        var containerId = DockerOutput.ContainerId(Docker($"run -d --rm -p 127.0.0.1::8080 {Image}"));

        try
        {
            // e.g. "127.0.0.1:49153"
            var mapping = Docker($"port {containerId} 8080/tcp").Trim().Split('\n')[0];
            var feed = new LocalNugetFeed(containerId, int.Parse(mapping[(mapping.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture));
            feed.WaitUntilServing();
            return feed;
        }
        catch
        {
            Docker($"rm -f {containerId}");
            throw;
        }
    }

    /// <summary>Publishes a minimal package of that id and version to the feed.</summary>
    public async Task PushAsync(string id, string version)
    {
        using var content = new MultipartFormDataContent();
        using var package = new StreamContent(FakeNugetPackageDownloader.Nupkg(id, version));
        content.Add(package, "package", $"{id}.{version}.nupkg");

        using var request = new HttpRequestMessage(HttpMethod.Put, $"{this.Host}/api/v2/package") { Content = content };
        request.Headers.Add("X-NuGet-ApiKey", "any");
        using var response = await this._client.SendAsync(request).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"The feed refused {id} {version}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync().ConfigureAwait(false)}");
        }
    }

    // a v3 feed's flat container addresses a package by its lower-case id
    [SuppressMessage("Globalization", "CA1308", Justification = "The NuGet v3 flat container is addressed by the lower-case package id; this is the feed's requirement, not a normalisation")]
    private static string FlatContainerId(string id) => id.ToLowerInvariant();

    /// <summary>The versions of a package the feed holds, as its flat container lists them (none when it has never been pushed to).</summary>
    public async Task<string[]> VersionsAsync(string id)
    {
        using var response = await this._client.GetAsync(new Uri($"{this.Host}/v3/package/{FlatContainerId(id)}/index.json")).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync().ConfigureAwait(false)).ConfigureAwait(false);
        return document.RootElement.GetProperty("versions").EnumerateArray().Select(v => v.GetString() ?? string.Empty).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>The nuspec of the package of that id and version the feed holds.</summary>
    public async Task<string> NuspecAsync(string id, string version)
    {
        var lower = FlatContainerId(id);
        var bytes = await this._client.GetByteArrayAsync(new Uri($"{this.Host}/v3/package/{lower}/{version}/{lower}.{version}.nupkg")).ConfigureAwait(false);
        using var archive = new ZipArchive(new MemoryStream(bytes));
        using var reader = new StreamReader(archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open());
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    // `docker run -d` returns once the container exists, not once the feed is serving
    private void WaitUntilServing()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, this.FeedUrl);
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
                throw new InvalidOperationException($"The feed at {this.Host} did not start serving within 60 seconds.");
            }

            Thread.Sleep(250);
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

        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return process.ExitCode == 0
            ? output
            : throw new InvalidOperationException($"'docker {arguments}' failed: {error.Trim()}");
    }
}
