using AwesomeAssertions;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Versioning;

public class VersionSetTests
{
    [Fact]
    public void VersionAtBuildTime_IsTheUpdatedVersionWhenThereIsOne()
    {
        var set = new VersionSet { Original = new Version(1, 0, 0), Updated = new Version(1, 1, 0) };

        set.VersionAtBuildTime.Should().Be(new Version(1, 1, 0));
        set.HasChanged.Should().BeTrue();
        set.Diff.Should().Be(VersionBump.Minor);
    }

    [Fact]
    public void VersionAtBuildTime_IsTheOriginalWhenNothingChanged()
    {
        var set = new VersionSet { Original = new Version(1, 0, 0), Updated = null };

        set.VersionAtBuildTime.Should().Be(new Version(1, 0, 0));
        set.HasChanged.Should().BeFalse();
        set.Diff.Should().BeNull();
    }
}
