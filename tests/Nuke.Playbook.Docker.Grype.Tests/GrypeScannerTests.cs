using System.Collections.Generic;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Docker.Grype.Cli;
using Nuke.Playbook.Docker.Scanning;
using Xunit;

namespace Nuke.Playbook.Docker.Grype.Tests;

public class GrypeScannerTests
{
    private sealed class FakeGrypeCli : IGrypeCli
    {
        public List<AbsolutePath> Scanned { get; } = [];

        public string Scan(AbsolutePath archive)
        {
            this.Scanned.Add(archive);
            return """{"matches":[{"vulnerability":{"id":"CVE-1","severity":"High"},"artifact":{"name":"a","version":"1"}}]}""";
        }
    }

    [Fact]
    public void Scan_GivesGrypeTheArchive_AndAnswersWithWhatItFoundInTheNamedImage()
    {
        var cli = new FakeGrypeCli();
        var archive = (AbsolutePath)"/tmp/build/docker/image-cache/web.tar";

        var result = new GrypeScanner(cli).Scan(new ImageToScan("ghcr.io/org/web:1.1.0-rc.1", "1.1.0-rc.1", archive));

        cli.Scanned.Should().Equal(archive);
        result.Scanner.Should().Be("Grype");
        result.Image.Should().Be("ghcr.io/org/web:1.1.0-rc.1");
        result.Count(Severity.High).Should().Be(1);
        result.Report.Should().Contain("CVE-1", "the scanner's own report is kept for the build's artifacts");
    }
}
