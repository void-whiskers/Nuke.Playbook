using AwesomeAssertions;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Docker.Tests.Cli;

// The sandbox reads ids and ports out of docker's output. The first `docker run` on a machine also reports pulling the image, which a
// warm laptop never shows and a fresh CI runner always does.
public class DockerSandboxTests
{
    private const string Pull = "Unable to find image 'registry:2' locally\n2: Pulling from library/registry\nDigest: sha256:abc\nStatus: Downloaded newer image for registry:2\n";

    [Fact]
    public void TheContainerIdAfterAFirstPull_IsTheLastLine()
    {
        DockerSandbox.LastLine(Pull + "4f3c2b1a9e8d\n").Should().Be("4f3c2b1a9e8d");
    }

    [Fact]
    public void WithNothingPulled_TheIdIsTheOutput()
    {
        DockerSandbox.LastLine("4f3c2b1a9e8d\n").Should().Be("4f3c2b1a9e8d");
    }

    [Fact]
    public void WindowsLineEndingsAndTrailingBlankLines_AreIgnored()
    {
        DockerSandbox.LastLine("Pulling from library/registry\r\n4f3c2b1a9e8d\r\n\r\n").Should().Be("4f3c2b1a9e8d");
    }

    [Fact]
    public void TheContainerIdOfARunThatHasToPullItsImage_IsFoundEveryTime()
    {
        // a throwaway image, removed first so that this run pulls it as a runner that has never seen it does: a warm machine would otherwise never show what a fresh one prints
        DockerSandbox.Docker("rmi -f hello-world", ignoreFailure: true);
        var id = DockerOutput.ContainerId(DockerSandbox.Docker("run -d hello-world", stdoutOnly: true));
        DockerSandbox.Docker($"rm -f {id}", ignoreFailure: true);

        id.Should().MatchRegex("^[0-9a-f]{64}$");
    }
}
