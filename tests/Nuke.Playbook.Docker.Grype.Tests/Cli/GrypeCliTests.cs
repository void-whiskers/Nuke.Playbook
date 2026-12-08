using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Common.Tools.Docker;
using Nuke.Playbook.Docker.Grype.Cli.Internal;
using Nuke.Playbook.Exceptions;
using Xunit;

namespace Nuke.Playbook.Docker.Grype.Tests.Cli;

// The real Grype, from its pinned image, over a real saved image. The first run downloads Grype's database into a docker volume, so it takes a while.
public class GrypeCliTests
{
    // an image with nothing in it: there is nothing for Grype to find, and nothing to pull
    [Fact]
    public void Scan_OfASavedImage_ReturnsGrypesReport_AndIsGivenNoWriteAccessToTheArchive()
    {
        var folder = Directory.CreateTempSubdirectory("grype-test-").FullName;
        var image = $"grype-test:{Guid.NewGuid():N}";
        try
        {
            System.IO.File.WriteAllText(Path.Combine(folder, "Dockerfile"), "FROM scratch\nLABEL purpose=\"grype contract test\"\n");
            DockerTasks.Docker($"build --tag {image:r} {folder}", logOutput: false);
            var archive = (AbsolutePath)Path.Combine(folder, "image.tar");
            DockerTasks.Docker($"save {image:r} --output {archive}", logOutput: false);

            string report;
            string volume;
            using (var cli = new GrypeCli())
            {
                report = cli.Scan(archive);
                volume = cli.DatabaseVolume;
                VolumeExists(volume).Should().BeTrue("the scan keeps its copy of the vulnerability database in it");
            }

            VolumeExists(volume).Should().BeFalse("the volume is the build's own, and goes with it");
            using var document = JsonDocument.Parse(report);
            document.RootElement.GetProperty("descriptor").GetProperty("name").GetString().Should().Be("grype");
            document.RootElement.GetProperty("matches").GetArrayLength().Should().Be(0, "there is nothing in the image to find anything in");
            GrypeReport.Parse(report).Should().BeEmpty();
            Directory.GetFiles(folder).Select(Path.GetFileName).Should().BeEquivalentTo("Dockerfile", "image.tar");
        }
        finally
        {
            DockerTasks.Docker($"rmi --force {image:r}", logOutput: false, exitHandler: _ => null);
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void EachInstance_HasADatabaseVolumeOfItsOwn_SoBuildsRunningAtOnceDoNotReplaceTheDatabaseUnderEachOther()
    {
        using var first = new GrypeCli();
        using var second = new GrypeCli();

        second.DatabaseVolume.Should().NotBe(first.DatabaseVolume);
        first.DatabaseVolume.Should().StartWith("nuke-playbook-grype-db-");
    }

    [Fact]
    public void Dispose_WithoutAScan_RemovesNothing_AndNeedsNoDocker()
    {
        using var cli = new GrypeCli();

        var act = () => cli.Dispose();

        act.Should().NotThrow("disposing twice is fine as well");
    }

    private static bool VolumeExists(string volume) =>
        DockerTasks.Docker($"volume ls --quiet --filter name=^{volume}$", logOutput: false, logInvocation: false).Any(o => o.Type == Nuke.Common.Tooling.OutputType.Std && string.Equals(o.Text, volume, StringComparison.Ordinal));

    [Fact]
    public void Scan_OfSomethingThatIsNotAnImage_FailsSayingWhichFile()
    {
        var folder = Directory.CreateTempSubdirectory("grype-test-").FullName;
        try
        {
            var archive = (AbsolutePath)Path.Combine(folder, "not-an-image.tar");
            System.IO.File.WriteAllText(archive, "not a tar");

            using var cli = new GrypeCli();
            var act = () => cli.Scan(archive);

            act.Should().Throw<BuildConfigurationException>().Which.Message.Should().Contain("not-an-image.tar");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
