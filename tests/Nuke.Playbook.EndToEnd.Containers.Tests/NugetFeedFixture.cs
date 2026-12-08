using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

/// <summary>
/// One throwaway NuGet feed for all the tests of a class, started the first time a test asks for it (so not before the test has
/// checked that docker is there) and removed when the class is done.
/// <para>
/// The feed is plain http, which the .NET SDK refuses to push to unless a NuGet.Config says the source may be insecure. The tools run in the
/// test's output folder, so the config goes there for as long as the feed lives. (A real feed is https, and needs nothing.)
/// </para>
/// </summary>
[SuppressMessage("Performance", "CA1515", Justification = "xUnit class fixtures must be public")]
public sealed class NugetFeedFixture : IDisposable
{
    private static readonly string _config = Path.Combine(AppContext.BaseDirectory, "NuGet.Config");

    private readonly Lazy<LocalNugetFeed> _feed = new(Start);

    internal LocalNugetFeed Feed => this._feed.Value;

    public void Dispose()
    {
        if (this._feed.IsValueCreated)
        {
            this._feed.Value.Dispose();
            System.IO.File.Delete(_config);
        }
    }

    private static LocalNugetFeed Start()
    {
        var feed = LocalNugetFeed.Start();
        System.IO.File.WriteAllText(_config, $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <packageSources>\n    <add key=\"e2e-feed\" value=\"{feed.FeedUrl}\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n");
        return feed;
    }
}
