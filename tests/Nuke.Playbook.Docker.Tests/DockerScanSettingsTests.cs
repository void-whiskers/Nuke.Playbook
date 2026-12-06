using System;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Docker.Scanning;
using Xunit;

namespace Nuke.Playbook.Docker.Tests;

// What the build does with what a scan finds is set by one parameter
public class DockerScanSettingsTests
{
    [Theory]
    [InlineData("none")]
    [InlineData("NONE")]
    [InlineData(" none ")]
    public void From_None_OnlyReports(string setting) => DockerScanSettings.From(setting).FailOn.Should().BeNull();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void From_NothingAtAll_FailsOnACriticalVulnerability(string? setting) => DockerScanSettings.From(setting).FailOn.Should().Be(Severity.Critical);

    [Theory]
    [InlineData("high", Severity.High)]
    [InlineData("Critical", Severity.Critical)]
    [InlineData(" low ", Severity.Low)]
    [InlineData("negligible", Severity.Negligible)]
    public void From_ASeverity_FailsAtThatSeverity(string setting, Severity expected) => DockerScanSettings.From(setting).FailOn.Should().Be(expected);

    [Theory]
    [InlineData(null, Severity.High)]
    [InlineData("none", Severity.High)]
    [InlineData("critical", Severity.High)]
    [InlineData("high", Severity.High)]
    [InlineData("medium", Severity.Medium)]
    [InlineData("low", Severity.Low)]
    [InlineData("negligible", Severity.Negligible)]
    public void ListedFrom_IsHighOrTheSeverityThatFailsTheBuildWhenThatIsLower(string? setting, Severity expected) => DockerScanSettings.From(setting).ListedFrom.Should().Be(expected);

    [Theory]
    [InlineData("severe")]
    [InlineData("unknown")]
    [InlineData("9")]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("low,high")]
    [InlineData("Low, High")]
    public void From_ANameThatIsNotASeverityToFailOn_SaysWhatCanBeUsed(string setting)
    {
        var act = () => DockerScanSettings.From(setting);

        act.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("none, negligible, low, medium, high or critical");
    }
}
