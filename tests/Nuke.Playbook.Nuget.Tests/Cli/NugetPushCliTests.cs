using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Playbook.Nuget.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.Nuget.Tests.Cli;

// Contract tests: NugetPushCli runs the real `dotnet nuget push`, against a folder feed (a directory is a valid source, so no server and
// no network). The directory has a space in its name, as a real checkout's can.
public sealed class NugetPushCliTests : IDisposable
{
    private readonly NugetPushCli _cli = new();
    private readonly string _feed;
    private readonly string _packages;
    private readonly string _root = Directory.CreateTempSubdirectory("playbook nuget ").FullName;

    public NugetPushCliTests()
    {
        this._feed = Path.Combine(this._root, "feed");
        this._packages = Path.Combine(this._root, "packages");
        Directory.CreateDirectory(this._feed);
        Directory.CreateDirectory(this._packages);
    }

    public void Dispose() => Directory.Delete(this._root, recursive: true);

    private AbsolutePath Package(string id, string version) => NupkgFile.Create(this._packages, id, version);

    private string[] Pushed() =>
        Directory.GetFiles(this._feed, "*.nupkg", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    [Fact]
    public void Push_PutsEveryPackageInTheFeed()
    {
        this._cli.Push([this.Package("Alpha", "1.0.0"), this.Package("Beta", "2.1.0")], this._feed, token: null);

        this.Pushed().Should().Equal("Alpha.1.0.0.nupkg", "Beta.2.1.0.nupkg");
    }

    [Fact]
    public void Push_ThePackageTheFeedAlreadyHas_IsSkippedNotAnError()
    {
        var package = this.Package("Alpha", "1.0.0");
        this._cli.Push([package], this._feed, token: null);

        var again = () => this._cli.Push([package], this._feed, token: null);

        again.Should().NotThrow("a rerun of a push that already happened must not fail the build");
        this.Pushed().Should().Equal("Alpha.1.0.0.nupkg");
    }

    [Fact]
    public void Push_WithAnApiKey_StillPushes()
    {
        this._cli.Push([this.Package("Alpha", "1.0.0")], this._feed, token: "a-key");

        this.Pushed().Should().Equal("Alpha.1.0.0.nupkg");
    }

    [Fact]
    public void Push_AFileThatIsNotThere_Fails()
    {
        var push = () => this._cli.Push([(AbsolutePath)Path.Combine(this._packages, "Missing.1.0.0.nupkg")], this._feed, token: null);

        push.Should().Throw<ProcessException>();
    }
}
