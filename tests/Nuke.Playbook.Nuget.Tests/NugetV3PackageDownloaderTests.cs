using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.Nuget.Cli.Internal;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Nuget.Tests;

// The downloader talks to a v3 feed over plain HTTP: a service index naming the PackageBaseAddress, then the nupkg beneath it.
// A small in-process listener stands in for the feed so the failure paths can be driven without a container.
public sealed class NugetV3PackageDownloaderTests
{
    private static LibraryPromotion Promotion() => new()
    {
        Artifact = new DotnetPack { ProjectFile = (AbsolutePath)"/repo/Lib/Lib.csproj", Name = "Lib" },
        Versions = new VersionSet { Original = new Version(1, 1, 0), Updated = Version.Parse("1.2.0-rc.1") },
    };

    [Theory]
    [InlineData(null, "token")]
    [InlineData("", "token")]
    [InlineData("https://feed.example/v3", null)]
    [InlineData("https://feed.example/v3", " ")]
    public async Task Download_WithoutAFeedAndToken_Refuses(string? feed, string? token)
    {
        var downloader = new NugetV3PackageDownloader(new NugetFeedSettings(feed, token));

        var act = () => downloader.DownloadAsync(Promotion());

        (await act.Should().ThrowAsync<InvalidOperationException>().ConfigureAwait(true)).Which.Message.Should().Contain("Nuget Feed and Token are required");
    }

    [Fact]
    public async Task Download_FromAFeedWithNoPackageBaseAddress_SaysItIsNotAV3Feed()
    {
        using var feed = new StubFeed(baseUrl => """{"version":"3.0.0","resources":[{"@id":"x","@type":"SearchQueryService"}]}""");
        var downloader = new NugetV3PackageDownloader(new NugetFeedSettings($"{feed.Url}/v3", "token"));

        var act = () => downloader.DownloadAsync(Promotion());

        (await act.Should().ThrowAsync<InvalidOperationException>().ConfigureAwait(true)).Which.Message.Should().Contain("has no PackageBaseAddress resource");
    }

    [Theory]
    [InlineData("/v3")]
    [InlineData("/v3/")]
    [InlineData("/v3/index.json")]
    public async Task Download_FindsThePackageBeneathThePackageBaseAddress_WhateverFormTheFeedUrlTakes(string path)
    {
        using var feed = new StubFeed(baseUrl => $$"""{"version":"3.0.0","resources":[{"@id":"{{baseUrl}}/flat/","@type":"PackageBaseAddress/3.0.0"}]}""");
        var downloader = new NugetV3PackageDownloader(new NugetFeedSettings($"{feed.Url}{path}", "token"));

        var stream = await downloader.DownloadAsync(Promotion()).ConfigureAwait(true);
        await using (stream.ConfigureAwait(true))
        {
            using var reader = new StreamReader(stream);
            (await reader.ReadToEndAsync().ConfigureAwait(true)).Should().Be("package-bytes");
        }

        feed.Requests.Should().Contain("/flat/lib/1.2.0-rc.1/lib.1.2.0-rc.1.nupkg");
        feed.Authorization.Should().Be("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("token:token")));
    }

    [Fact]
    public async Task Download_ASecondTime_ReusesTheClientAndTheResolvedBaseAddress()
    {
        using var feed = new StubFeed(baseUrl => $$"""{"version":"3.0.0","resources":[{"@id":"{{baseUrl}}/flat","@type":"PackageBaseAddress/3.0.0"}]}""");
        var downloader = new NugetV3PackageDownloader(new NugetFeedSettings($"{feed.Url}/v3", "token"));

        var first = await downloader.DownloadAsync(Promotion()).ConfigureAwait(true);
        await first.DisposeAsync().ConfigureAwait(true);
        var second = await downloader.DownloadAsync(Promotion()).ConfigureAwait(true);
        await second.DisposeAsync().ConfigureAwait(true);

        feed.Requests.FindAll(r => r.EndsWith("index.json", StringComparison.Ordinal)).Should().ContainSingle("the service index is only read once");
    }

    private sealed class StubFeed : IDisposable
    {
        private readonly HttpListener _listener = new();

        public StubFeed(Func<string, string> serviceIndex)
        {
            var port = FreePort();
            this.Url = $"http://localhost:{port}";
            this._listener.Prefixes.Add($"{this.Url}/");
            this._listener.Start();
            _ = this.ServeAsync(serviceIndex);
        }

        public string Url { get; }

        public List<string> Requests { get; } = [];

        public string? Authorization { get; private set; }

        // closing the listener ends the serving loop, which then finishes on its own
        public void Dispose() => this._listener.Close();

        private static int FreePort()
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private async Task ServeAsync(Func<string, string> serviceIndex)
        {
            while (this._listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await this._listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                var path = context.Request.Url!.AbsolutePath;
                this.Requests.Add(path);
                this.Authorization = context.Request.Headers["Authorization"];
                var body = path.EndsWith("index.json", StringComparison.Ordinal) || path.TrimEnd('/').EndsWith("/v3", StringComparison.Ordinal)
                    ? serviceIndex(this.Url)
                    : "package-bytes";
                var bytes = Encoding.UTF8.GetBytes(body);
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                context.Response.Close();
            }
        }
    }
}
