using AwesomeAssertions;
using Nuke.Playbook.Octopus.Internal;
using Nuke.Playbook.Versioning;
using Xunit;

namespace Nuke.Playbook.Octopus.Tests;

public class OctopusChannelsTests
{
    [Theory]
    [InlineData(BuildType.Branch, "00.Development")]
    [InlineData(BuildType.PullRequest, "00.Development")]
    [InlineData(BuildType.ReleaseCandidate, "01.Releases")]
    [InlineData(BuildType.Release, "02.Production")]
    [InlineData(BuildType.VersioningPullRequest, "")]
    public void ABuildReleasesToTheChannelForItsKind(BuildType buildType, string channel) =>
        OctopusChannels.For(buildType).Should().Be(channel);
}
