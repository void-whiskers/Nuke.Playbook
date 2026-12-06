using AwesomeAssertions;
using Nuke.Playbook.Docker.Scanning;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

// What counts towards failing a build: as serious as the threshold, and something that can be done about it
public class ScanResultTests
{
    private static ScanResult Result(params ScanFinding[] findings) => new("grype", "img:1", findings);

    [Fact]
    public void CountFixable_CountsTheFindingsThatAreAsSeriousAsTheSeverity_AndHaveAFix()
    {
        var result = Result(
            new ScanFinding("A", Severity.Critical, "p", "1", "2"),
            new ScanFinding("B", Severity.Critical, "p", "1", null),
            new ScanFinding("C", Severity.High, "p", "1", "2"),
            new ScanFinding("D", Severity.Low, "p", "1", "2"),
            new ScanFinding("E", Severity.High, "p", "1", " "));

        result.CountFixable(Severity.High).Should().Be(2);
        result.CountFixable(Severity.Critical).Should().Be(1);
        result.CountFixable(Severity.Low).Should().Be(3);
    }

    [Fact]
    public void Count_StillCountsTheFindingsThatHaveNoFix() =>
        Result(new ScanFinding("B", Severity.Critical, "p", "1", null)).Count(Severity.Critical).Should().Be(1);
}
