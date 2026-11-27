using System;
using System.IO;
using AwesomeAssertions;
using Nuke.Common.Tooling;
using Nuke.Playbook.Nuget.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.Nuget.Tests.Cli;

// Contract tests: NugetPushCli pushing over http to a feed that is a real server, so the API key, the duplicate handling and a refusal are seen as the
// server sees them (the folder-feed tests cannot show any of that).
public sealed class NugetPushCliOverHttpTests : IClassFixture<HttpFeed>, IDisposable
{
    private readonly NugetPushCli _cli = new();
    private readonly HttpFeed _feed;
    private readonly string _folder = Directory.CreateTempSubdirectory("playbook nuget http ").FullName;

    public NugetPushCliOverHttpTests(HttpFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        this._feed = feed;
        feed.PushStatus = 201;
    }

    public void Dispose() => Directory.Delete(this._folder, recursive: true);

    [Fact]
    public void Push_SendsThePackageToTheFeedWithTheApiKey()
    {
        var before = this._feed.Pushes.Count;

        this._cli.Push([NupkgFile.Create(this._folder, "Alpha", "1.0.0")], this._feed.IndexUrl, "secret-key");

        this._feed.Pushes.Should().HaveCount(before + 1);
        this._feed.Pushes[^1].ApiKey.Should().Be("secret-key");
        this._feed.Pushes[^1].Path.Should().Be("/api/v2/package/", "the address the feed's service index gave for publishing");
    }

    [Fact]
    public void Push_WithoutAToken_SendsNoApiKey()
    {
        this._cli.Push([NupkgFile.Create(this._folder, "Alpha", "1.0.0")], this._feed.IndexUrl, token: null);

        this._feed.Pushes[^1].ApiKey.Should().BeNullOrEmpty();
    }

    [Fact]
    public void Push_ThePackageTheFeedAlreadyHas_IsSkippedNotAnError()
    {
        this._feed.PushStatus = 409;

        var push = () => this._cli.Push([NupkgFile.Create(this._folder, "Alpha", "1.0.0")], this._feed.IndexUrl, "secret-key");

        push.Should().NotThrow("a rerun of a push that already happened must not fail the build");
    }

    [Fact]
    public void Push_WhenTheFeedRefuses_Fails()
    {
        this._feed.PushStatus = 500;

        var push = () => this._cli.Push([NupkgFile.Create(this._folder, "Alpha", "1.0.0")], this._feed.IndexUrl, "secret-key");

        push.Should().Throw<ProcessException>();
    }
}
