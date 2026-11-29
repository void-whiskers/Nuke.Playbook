using AwesomeAssertions;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Versioning;

public class VersionTests
{
    // the precedence order from the semver spec, lowest first
    private static readonly string[] _specOrder =
    [
        "1.0.0-alpha",
        "1.0.0-alpha.1",
        "1.0.0-alpha.beta",
        "1.0.0-beta",
        "1.0.0-beta.2",
        "1.0.0-beta.11",
        "1.0.0-rc.1",
        "1.0.0",
        "1.0.1",
        "1.1.0",
        "2.0.0",
    ];

    [Theory]
    [InlineData("1.2.3", 1, 2, 3, "", "")]
    [InlineData("1", 1, 0, 0, "", "")]
    [InlineData("1.2", 1, 2, 0, "", "")]
    [InlineData("  4.5.6  ", 4, 5, 6, "", "")]
    [InlineData("1.2.3-rc.1", 1, 2, 3, "rc.1", "")]
    [InlineData("1.2.3+abc", 1, 2, 3, "", "abc")]
    [InlineData("1.2.3-rc.1+abc.7", 1, 2, 3, "rc.1", "abc.7")]
    public void Parse_ReadsEveryComponent(string text, int major, int minor, int patch, string prerelease, string build)
    {
        var version = Version.Parse(text);

        version.Major.Should().Be(major);
        version.Minor.Should().Be(minor);
        version.Patch.Should().Be(patch);
        version.Prerelease.Should().Be(prerelease);
        version.Build.Should().Be(build);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.3-")]
    [InlineData("-1.2.3")]
    public void Parse_WithAnInvalidVersion_Throws(string text)
    {
        var act = () => Version.Parse(text);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("1")]
    [InlineData("1.2")]
    public void Parse_InStrictMode_RequiresMinorAndPatch(string text)
    {
        var act = () => Version.Parse(text, strict: true);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Parse_InStrictMode_AcceptsAFullVersion()
    {
        Version.Parse("1.2.3", strict: true).Should().Be(new Version(1, 2, 3));
    }

    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("1", true)]
    [InlineData("1.2.3-rc.1+b", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("nope", false)]
    [InlineData("99999999999.0.0", false)]
    [InlineData("1.99999999999.0", false)]
    [InlineData("1.2.99999999999", false)]
    public void TryParse_SaysWhetherTheTextIsAVersion(string text, bool expected)
    {
        Version.TryParse(text, out var version).Should().Be(expected);

        (version is not null).Should().Be(expected);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("1.2")]
    public void TryParse_InStrictMode_RejectsAVersionWithoutMinorAndPatch(string text)
    {
        Version.TryParse(text, out var version, strict: true).Should().BeFalse();

        version.Should().BeNull();
    }

    [Fact]
    public void TryParse_ReadsEveryComponent()
    {
        Version.TryParse("3.4.5-beta.2+meta", out var version).Should().BeTrue();

        version.Should().Be(new Version(3, 4, 5, "beta.2", "meta"));
    }

    [Theory]
    [InlineData(1, 2, 3, null, null, "1.2.3")]
    [InlineData(1, 2, 3, "rc", null, "1.2.3-rc")]
    [InlineData(1, 2, 3, "rc", "5", "1.2.3-rc.5")]
    [InlineData(0, 1, 0, "local", "9999", "0.1.0-local.9999")]
    [InlineData(10, 20, 30, "", "", "10.20.30")]
    public void ToString_JoinsPrereleaseWithADashAndBuildWithADot(int major, int minor, int patch, string? prerelease, string? build, string expected)
    {
        new Version(major, minor, patch, prerelease, build).ToString().Should().Be(expected);
    }

    [Fact]
    public void ImplicitConversions_GoBothWays()
    {
        Version version = "2.3.4-rc";
        string text = version;

        version.Should().Be(new Version(2, 3, 4, "rc"));
        text.Should().Be("2.3.4-rc");
    }

    [Fact]
    public void Constructor_FromASystemVersion_UsesTheRevisionAsThePatchAndTheBuildAsBuildMetadata()
    {
        var version = new Version(new System.Version(1, 2, 3, 4));

        version.Major.Should().Be(1);
        version.Minor.Should().Be(2);
        version.Patch.Should().Be(4);
        version.Build.Should().Be("3");
        version.Prerelease.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_FromASystemVersionWithoutABuildOrRevision_LeavesThemEmpty()
    {
        var version = new Version(new System.Version(1, 2));

        version.Patch.Should().Be(0);
        version.Build.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_FromANullSystemVersion_Throws()
    {
        var act = () => new Version(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    // a null the compiler cannot see through, so the null checks below are not flagged as dead code
    private static Version? Nothing() => null;

    [Fact]
    public void Empty_IsZero()
    {
        Version.Empty.Should().Be(new Version(0, 0, 0));
    }

    [Fact]
    public void CompareTo_FollowsTheSemverPrecedenceOrder()
    {
        for (var i = 0; i < _specOrder.Length - 1; i++)
        {
            var lower = Version.Parse(_specOrder[i]);
            var higher = Version.Parse(_specOrder[i + 1]);

            lower.CompareTo(higher).Should().BeNegative($"{lower} < {higher}");
            higher.CompareTo(lower).Should().BePositive($"{higher} > {lower}");
            (lower < higher).Should().BeTrue();
            (lower <= higher).Should().BeTrue();
            (higher > lower).Should().BeTrue();
            (higher >= lower).Should().BeTrue();
        }
    }

    [Fact]
    public void CompareTo_OrdersByBuildWhenPrecedenceIsTheSame()
    {
        var withoutBuild = new Version(1, 0, 0, "rc");
        var build2 = new Version(1, 0, 0, "rc", "2");
        var build10 = new Version(1, 0, 0, "rc", "10");

        withoutBuild.CompareTo(build2).Should().BeNegative();
        build2.CompareTo(build10).Should().BeNegative("build numbers compare as numbers");
        build10.CompareTo(withoutBuild).Should().BePositive();
    }

    [Fact]
    public void CompareTo_Null_IsGreater()
    {
        new Version(1, 0, 0).CompareTo((Version?)null).Should().Be(1);
    }

    [Fact]
    public void CompareTo_AnObject_ComparesAsAVersion()
    {
        new Version(1, 0, 0).CompareTo((object)new Version(2, 0, 0)).Should().BeNegative();
    }

    [Fact]
    public void Compare_HandlesNullsAndTheSameInstance()
    {
        var version = new Version(1, 0, 0);

        Version.Compare(version, version).Should().Be(0);
        Version.Compare(null, version).Should().Be(-1);
        Version.Compare(version, null).Should().Be(1);
        Version.Compare(null, null).Should().Be(0);
    }

    [Fact]
    public void PrecedenceMatches_IgnoresBuildMetadata()
    {
        new Version(1, 2, 3, "rc", "1").PrecedenceMatches(new Version(1, 2, 3, "rc", "2")).Should().BeTrue();
        new Version(1, 2, 3, "rc").PrecedenceMatches(new Version(1, 2, 3, "beta")).Should().BeFalse();
        new Version(1, 2, 3).CompareByPrecedence(null).Should().Be(1);
    }

    [Fact]
    public void Equality_ComparesEveryComponent()
    {
        var version = new Version(1, 2, 3, "rc", "4");

        version.Equals(new Version(1, 2, 3, "rc", "4")).Should().BeTrue();
        (version == new Version(1, 2, 3, "rc", "4")).Should().BeTrue();
        (version != new Version(1, 2, 3, "rc", "5")).Should().BeTrue();
        version.Equals(new Version(1, 2, 3, "rc")).Should().BeFalse();
        version.Equals(new Version(1, 2, 4, "rc", "4")).Should().BeFalse();
        version.Equals(new Version(1, 3, 3, "rc", "4")).Should().BeFalse();
        version.Equals(new Version(2, 2, 3, "rc", "4")).Should().BeFalse();
        version.Equals((object?)Nothing()).Should().BeFalse();
        version.Equals((object)version).Should().BeTrue();
    }

    [Fact]
    public void StaticEquals_HandlesNullsAndTheSameInstance()
    {
        var version = new Version(1, 0, 0);

        Version.Equals(version, version).Should().BeTrue();
        Version.Equals(null, null).Should().BeTrue();
        Version.Equals(version, Nothing()).Should().BeFalse();
        Version.Equals(Nothing(), version).Should().BeFalse();
        (version == Nothing()).Should().BeFalse();
        (Nothing() == version).Should().BeFalse();
    }

    [Fact]
    public void GetHashCode_IsTheSameForEqualVersions()
    {
        new Version(1, 2, 3, "rc", "4").GetHashCode().Should().Be(new Version(1, 2, 3, "rc", "4").GetHashCode());
    }

    [Fact]
    public void Change_ReplacesOnlyTheComponentsGiven()
    {
        var version = new Version(1, 2, 3, "rc", "4");

        version.Change().Should().Be(version);
        version.Change(major: 9).Should().Be(new Version(9, 2, 3, "rc", "4"));
        version.Change(minor: 9).Should().Be(new Version(1, 9, 3, "rc", "4"));
        version.Change(patch: 9).Should().Be(new Version(1, 2, 9, "rc", "4"));
        version.Change(prerelease: "beta").Should().Be(new Version(1, 2, 3, "beta", "4"));
        version.Change(build: "9").Should().Be(new Version(1, 2, 3, "rc", "9"));
    }

    [Fact]
    public void ReleaseVersion_DropsThePrereleaseAndBuild()
    {
        new Version(1, 2, 3, "rc", "4").ReleaseVersion().Should().Be(new Version(1, 2, 3));
    }

    [Theory]
    [InlineData("1.0.0", "2.0.0", VersionBump.Major)]
    [InlineData("1.4.0", "2.0.0", VersionBump.Major)]
    [InlineData("1.0.0", "1.1.0", VersionBump.Minor)]
    [InlineData("1.0.0", "1.0.1", VersionBump.Patch)]
    [InlineData("1.0.0", "2.5.7", VersionBump.Major)]
    public void Diff_ReturnsTheHighestBumpFromLeftToRight(string left, string right, VersionBump expected)
    {
        (Version.Parse(left) | Version.Parse(right)).Should().Be(expected);
    }

    [Fact]
    public void Diff_WhenNothingIsHigher_ReturnsNull()
    {
        (new Version(1, 2, 3) | new Version(1, 2, 3)).Should().BeNull();
    }
}
