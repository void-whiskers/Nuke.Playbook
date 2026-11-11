using AwesomeAssertions;
using Nuke.Playbook.Docker.Internal;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

// When a local build runs docker: whenever docker is available, and never decided for a build server.
public class LocalDockerPolicyTests
{
    private static LocalDockerDecision Decide(bool serverBuild = false, bool push = false, bool available = true) =>
        LocalDockerPolicy.Decide(serverBuild, push, () => available);

    [Fact]
    public void DockerAvailable_RunsDockerAndSaysItWasDetected()
    {
        Decide().Should().Be(new LocalDockerDecision(Enabled: true, Unavailable: false, AutoDetected: true));
    }

    [Fact]
    public void DockerNotAvailable_DoesNotRunDockerAndSaysItWasMissing()
    {
        Decide(available: false).Should().Be(new LocalDockerDecision(Enabled: false, Unavailable: true, AutoDetected: true));
    }

    [Fact]
    public void LocalDockerPushAndDockerAvailable_RunsDockerWithoutCallingItDetected()
    {
        Decide(push: true).Should().Be(new LocalDockerDecision(Enabled: true, Unavailable: false, AutoDetected: false));
    }

    [Fact]
    public void LocalDockerPushAndDockerNotAvailable_DoesNotRunDocker()
    {
        Decide(push: true, available: false).Should().Be(new LocalDockerDecision(Enabled: false, Unavailable: true, AutoDetected: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABuildServer_IsNotDecidedHereAndDoesNotCheckForDocker(bool push)
    {
        var asked = false;

        var decision = LocalDockerPolicy.Decide(true, push, () => asked = true);

        decision.Should().Be(default(LocalDockerDecision));
        asked.Should().BeFalse("a build server always runs docker, and the check runs a process");
    }
}
