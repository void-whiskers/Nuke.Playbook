using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Playbook.EndToEnd.Harness;
using Xunit;
using Xunit.Abstractions;

namespace Nuke.Playbook.EndToEnd.Containers.Tests;

// A release through a real NuGet v3 feed (a throwaway container): the candidate build's push, the promote workflow's download of that
// candidate (the feed's service index, its flat-container address, the .nupkg itself), the rewrite to the release version and the push back
// all run for real, and the feed is asked what it ends up holding. Only `dotnet pack` is faked, to the extent of writing the package a
// real one would have made. Needs docker - the tests fail without it.
[Collection(EndToEndRuns.Name)]
[RequiresDocker]
public class NugetFeedEndToEndTests : IClassFixture<NugetFeedFixture>
{
    private readonly NugetFeedFixture _feed;
    private readonly ITestOutputHelper _output;

    public NugetFeedEndToEndTests(ITestOutputHelper output, NugetFeedFixture feed)
    {
        this._output = output;
        this._feed = feed;
    }

    private E2EResult Run(PackageScenario scenario, PlaybookTarget? entry = null)
    {
        var result = scenario.Run(entry);
        this._output.WriteLine(result.Log);
        return result;
    }

    [Fact]
    public async Task ARelease_PushesTheCandidateToTheFeed_ThenPromotesItThereToTheReleaseVersion()
    {
        using var scenario = new PackageScenario { FakeNugetFeed = false, FakeNugetPush = false };
        scenario.DotNet.WritePackages = true;
        scenario.Fixture
            .WithParameter("NugetFeed", this._feed.Feed.FeedUrl)
            .WithParameter("NugetToken", "FEED-TOKEN");
        scenario.Fixture.Git.RemoteBranches = ["release-1.1.0"];
        scenario.Fixture.Github.DefaultBranch = "release-1.1.0";

        // the candidate build packs the library and pushes it, for real, to the feed
        var candidate = this.Run(scenario.PushBuild("release-1.1.0", runId: 101).Expecting("DotNetNugetPack", "DotNetNugetPush"));
        candidate.ExitCode.Should().Be(0, candidate.Log);
        var rc = Regex.Match(candidate.Log, @"src/Lib @ 1\.0\.0 => (?<rc>1\.1\.0-rc\.\d+)", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups["rc"].Value;
        rc.Should().NotBeEmpty();
        (await this._feed.Feed.VersionsAsync("Lib").ConfigureAwait(true)).Should().Equal(rc);

        this.Run(scenario.PullRequestBuild("release-1.1.0", "main", number: 7)).ExitCode.Should().Be(0);

        // the promote workflow downloads that candidate from the feed, rewrites it to the release version and pushes it back
        var release = this.Run(scenario.PushBuild("main", runId: 103).Expecting("DotNetPromote", "CoreWorkflowTasks"), PlaybookTarget.Promote);

        release.ExitCode.Should().Be(0, release.Log);
        (await this._feed.Feed.VersionsAsync("Lib").ConfigureAwait(true)).Should().Equal("1.1.0", rc);
        var nuspec = await this._feed.Feed.NuspecAsync("Lib", "1.1.0").ConfigureAwait(true);
        nuspec.Should().Contain("<version>1.1.0</version>").And.NotContain(rc);
    }
}
