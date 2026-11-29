using AwesomeAssertions;
using Nuke.Playbook.TestHelpers;

namespace Nuke.Playbook.Tests;

// What `docker run -d` prints on a machine that has to pull the image first: the pull's progress and the id, in either order.
public class DockerOutputTests
{
    private const string Id = "3f5a9c1e7b2d4a6c8e0f1a3b5c7d9e1f2a4b6c8d0e2f4a6b8c0d2e4f6a8b0c1d";
    private const string Pull = "Unable to find image 'registry:2' locally\n2: Pulling from library/registry\nDigest: sha256:abc\nStatus: Downloaded newer image for registry:2\n";

    [Theory]
    [InlineData(Id + "\n")]
    [InlineData(Pull + Id + "\n")]
    [InlineData(Id + "\n" + Pull)]
    [InlineData("  " + Id + "  \r\n")]
    public void ContainerId_IsTheLineThatIsAnId_WhereverThePullOutputIs(string output)
    {
        DockerOutput.ContainerId(output).Should().Be(Id);
    }

    [Fact]
    public void ContainerId_WithNoId_SaysWhatDockerPrinted()
    {
        var act = () => DockerOutput.ContainerId("docker: Error response from daemon: pull access denied\n");

        act.Should().Throw<InvalidOperationException>().WithMessage("*pull access denied*");
    }
}
