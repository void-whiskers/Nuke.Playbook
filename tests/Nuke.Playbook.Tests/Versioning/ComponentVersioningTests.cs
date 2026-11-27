using System.Collections.Immutable;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Versioning;

public class ComponentVersioningTests
{
    // the build as a whole: last release 1.0.0, this build is a minor bump on a local branch
    private static readonly VersionSet _build = new()
    {
        Original = new Version(1, 0, 0),
        Updated = new Version(1, 1, 0, "local", "9999"),
    };

    private static VersionedBuildItem Item(string name, string released) => new(ImmutableArray<IBuildAction>.Empty)
    {
        Name = name,
        ItemFolder = (AbsolutePath)$"/repo/{name}",
        Version = new VersionSet { Original = Version.Parse(released), Updated = null },
    };

    [Fact]
    public void ComponentVersioning_BumpsEachChangedItemFromItsOwnVersionByTheBuildsBump()
    {
        var changed = Item("changed", "2.3.0");
        var untouched = Item("untouched", "5.0.0");

        var versioned = new ComponentVersioning([changed], _build).ApplyVersions([changed, untouched]);

        versioned.Should().HaveCount(2);
        versioned[0].Name.Should().Be("changed");
        versioned[0].Version.Original.Should().Be(new Version(2, 3, 0));
        versioned[0].Version.Updated.Should().Be(new Version(2, 4, 0, "local", "9999"), "a minor bump of its own 2.3.0, with the build's prerelease and number");
        versioned[0].ItemFolder.Should().Be(changed.ItemFolder);
    }

    [Fact]
    public void ComponentVersioning_LeavesUnchangedItemsExactlyAsTheyWere()
    {
        var changed = Item("changed", "2.3.0");
        var untouched = Item("untouched", "5.0.0");

        var versioned = new ComponentVersioning([changed], _build).ApplyVersions([changed, untouched]);

        versioned[1].Should().BeSameAs(untouched);
        versioned[1].Version.HasChanged.Should().BeFalse();
    }

    [Fact]
    public void ComponentVersioning_AMajorBuildBumpsTheMajorAndResetsTheRest()
    {
        var build = new VersionSet { Original = new Version(1, 0, 0), Updated = new Version(2, 0, 0, "rc", "1") };
        var item = Item("item", "4.5.6");

        var versioned = new ComponentVersioning([item], build).ApplyVersions([item]);

        versioned[0].Version.Updated.Should().Be(new Version(5, 0, 0, "rc", "1"));
    }

    [Fact]
    public void ComponentVersioning_WithNothingChanged_ReturnsEveryItemAsItWas()
    {
        var items = new[] { Item("a", "1.0.0"), Item("b", "2.0.0") };

        var versioned = new ComponentVersioning([], _build).ApplyVersions(items);

        versioned.Should().Equal(items);
    }

    [Fact]
    public void StaticVersioning_WhenAnythingChanged_GivesEveryItemTheBuildVersion()
    {
        var changed = Item("changed", "2.3.0");
        var untouched = Item("untouched", "5.0.0");

        var versioned = new StaticVersioning([changed], _build).ApplyVersions([changed, untouched]);

        versioned.Select(v => v.Version).Should().AllSatisfy(version => version.Should().BeSameAs(_build));
        versioned.Select(v => v.Name).Should().Equal("changed", "untouched");
    }

    [Fact]
    public void StaticVersioning_WhenNothingChanged_LeavesEveryItemAtTheLastReleaseWithNoNewVersion()
    {
        var versioned = new StaticVersioning([], _build).ApplyVersions([Item("a", "2.3.0"), Item("b", "5.0.0")]);

        versioned.Should().AllSatisfy(item =>
        {
            item.Version.Original.Should().Be(_build.Original);
            item.Version.Updated.Should().BeNull();
            item.Version.HasChanged.Should().BeFalse();
        });
    }
}
