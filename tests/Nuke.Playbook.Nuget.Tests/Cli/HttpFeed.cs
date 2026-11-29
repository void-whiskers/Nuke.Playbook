using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Nuke.Playbook.Nuget.Tests.Cli;

/// <summary>
/// A NuGet v3 feed that only takes pushes, over plain http on a free loopback port, with no container: it serves the service index, records what each push
/// carried (the API key above all) and answers with whatever status the test says. The .NET SDK refuses to push to an http source unless a NuGet.Config says
/// that source may be insecure; the tools run in the test's output folder, so the config goes there for as long as the feed lives.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit needs a class fixture to be public")]
[SuppressMessage("Design", "CA1001", Justification = "the listener is stopped and closed in DisposeAsync, which xunit calls")]
[SuppressMessage("Design", "CA1056", Justification = "NugetPushCli takes the feed as a string")]
public sealed class HttpFeed : IAsyncLifetime
{
    private static readonly string _config = Path.Combine(AppContext.BaseDirectory, "NuGet.Config");

    private readonly List<(string Path, string? ApiKey)> _pushes = [];
    private HttpListener? _listener;
    private Task? _serving;

    /// <summary>The status the feed answers a push with: 201 Created, 409 for a package it already has, 500 for a feed that is broken.</summary>
    public int PushStatus { get; set; } = 201;

    /// <summary>Every push the feed received: the address it was made to and the API key it carried.</summary>
    public IReadOnlyList<(string Path, string? ApiKey)> Pushes => this._pushes;

    public string IndexUrl { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        var port = FreePort();
        var address = $"http://127.0.0.1:{port}";
        this.IndexUrl = $"{address}/v3/index.json";
        this._listener = new HttpListener();
        this._listener.Prefixes.Add($"{address}/");
        this._listener.Start();
        this._serving = this.ServeAsync(address);
        await System.IO.File.WriteAllTextAsync(_config, $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <packageSources>\n    <add key=\"http-feed\" value=\"{this.IndexUrl}\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n").ConfigureAwait(false);
    }

    public async Task DisposeAsync()
    {
        this._listener?.Stop();
#pragma warning disable VSTHRD003 // the task is the serving loop this fixture started itself
        if (this._serving != null)
        {
            await this._serving.ConfigureAwait(false);
        }
#pragma warning restore VSTHRD003

        this._listener?.Close();

        System.IO.File.Delete(_config);
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private async Task ServeAsync(string address)
    {
        while (this._listener is { IsListening: true })
        {
            HttpListenerContext context;
            try
            {
                context = await this._listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            await this.AnswerAsync(context, address).ConfigureAwait(false);
        }
    }

    private async Task AnswerAsync(HttpListenerContext context, string address)
    {
        var request = context.Request;
        var response = context.Response;
        if (string.Equals(request.HttpMethod, "PUT", StringComparison.Ordinal))
        {
            await request.InputStream.CopyToAsync(Stream.Null).ConfigureAwait(false);
            this._pushes.Add((request.Url?.AbsolutePath ?? string.Empty, request.Headers["X-NuGet-ApiKey"]));
            response.StatusCode = this.PushStatus;
        }
        else
        {
            var index = $"{{\"version\":\"3.0.0\",\"resources\":[{{\"@id\":\"{address}/api/v2/package\",\"@type\":\"PackagePublish/2.0.0\"}}]}}";
            var bytes = Encoding.UTF8.GetBytes(index);
            response.ContentType = "application/json";
            await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        }

        response.Close();
    }
}
