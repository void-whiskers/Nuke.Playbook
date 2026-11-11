using AwesomeAssertions;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Versioning;

public class VersioningExtensionsTests
{
    private static readonly Version _released = new(1, 0, 0);

    [Theory]
    [InlineData(VersionBump.Major, "1.2.3", "2.0.0")]
    [InlineData(VersionBump.Minor, "1.2.3", "1.3.0")]
    [InlineData(VersionBump.Patch, "1.2.3", "1.2.4")]
    [InlineData(VersionBump.Major, "0.0.0", "1.0.0")]
    public void ApplyBump_RaisesTheComponentAndResetsTheOnesBelowIt(VersionBump bump, string version, string expected)
    {
        Version.Parse(version).ApplyBump(bump).Should().Be(Version.Parse(expected));
    }

    [Fact]
    public void ApplyBump_WithAnUnknownBump_LeavesTheVersionAlone()
    {
        new Version(1, 2, 3).ApplyBump((VersionBump)99).Should().Be(new Version(1, 2, 3));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(9, 1)]
    [InlineData(10, 2)]
    [InlineData(99, 2)]
    [InlineData(100, 3)]
    [InlineData(999, 3)]
    [InlineData(1_000, 4)]
    [InlineData(9_999, 4)]
    [InlineData(10_000, 5)]
    [InlineData(99_999, 5)]
    [InlineData(100_000, 6)]
    [InlineData(999_999, 6)]
    [InlineData(1_000_000, 7)]
    [InlineData(9_999_999, 7)]
    [InlineData(10_000_000, 8)]
    [InlineData(99_999_999, 8)]
    [InlineData(100_000_000, 9)]
    [InlineData(999_999_999, 9)]
    [InlineData(1_000_000_000, 10)]
    [InlineData(int.MaxValue, 10)]
    public void Digits_CountsTheDecimalDigits(int number, int digits)
    {
        number.Digits().Should().Be(digits);
    }

    private static BuildNumberData Start() => new(string.Empty, null, VersionBump.Minor, BuildType.Branch);

    private static PrInfo Pr(string source, string target, string id = "7", string buildNumber = "42") =>
        new(source, target, id, buildNumber, new HashSet<string>(StringComparer.Ordinal));

    [Fact]
    public void CalculateBuildVersion_ForAnOrdinaryPullRequest_IsAPullRequestPrerelease()
    {
        var data = Pr("feat/widget", "develop").CalculateBuildVersion(Start(), _released, "main");

        data.BuildType.Should().Be(BuildType.PullRequest);
        data.PreRelease.Should().Be("pull-7");
        data.BuildNumber.Should().Be("42");
        data.Bump.Should().Be(VersionBump.Minor);
    }

    [Theory]
    [InlineData("release-1.1.0", VersionBump.Minor)]
    [InlineData("release-2.0.0", VersionBump.Major)]
    [InlineData("release-1.0.1", VersionBump.Patch)]
    public void CalculateBuildVersion_ForAPullRequestIntoAReleaseBranch_BumpsByWhatTheBranchReleases(string target, VersionBump expected)
    {
        var data = Pr("feat/widget", target).CalculateBuildVersion(Start(), _released, "main");

        data.Bump.Should().Be(expected);
        data.BuildType.Should().Be(BuildType.PullRequest);
        data.PreRelease.Should().Be("pull-7");
    }

    [Theory]
    [InlineData("release-1.0.0", "the release branch is not ahead of the last release")]
    [InlineData("release-nonsense", "the branch name is not a version")]
    public void CalculateBuildVersion_ForAPullRequestIntoAReleaseBranchThatSaysNothing_KeepsTheBump(string target, string why)
    {
        var data = Pr("feat/widget", target).CalculateBuildVersion(Start(), _released, "main");

        data.Bump.Should().Be(VersionBump.Minor, why);
    }

    [Fact]
    public void CalculateBuildVersion_ForAReleaseBranchIntoTheBaseBranch_IsAVersioningPullRequest()
    {
        var data = Pr("release-1.1.0", "main").CalculateBuildVersion(Start(), _released, "main");

        data.BuildType.Should().Be(BuildType.VersioningPullRequest);
        data.PreRelease.Should().Be("versioning");
        data.BuildNumber.Should().BeEmpty("the version is what is about to be released, not a numbered build");
        data.Bump.Should().Be(VersionBump.Minor);
    }

    [Fact]
    public void CalculateBuildVersion_MatchesTheBaseBranchIgnoringCase()
    {
        var data = Pr("release-2.0.0", "MAIN").CalculateBuildVersion(Start(), _released, "main");

        data.BuildType.Should().Be(BuildType.VersioningPullRequest);
        data.Bump.Should().Be(VersionBump.Major);
    }

    [Fact]
    public void CalculateBuildVersion_ForAReleaseBranchThatIsNotAheadOfTheLastRelease_StaysAnOrdinaryPullRequest()
    {
        var data = Pr("release-1.0.0", "main").CalculateBuildVersion(Start(), _released, "main");

        data.BuildType.Should().Be(BuildType.PullRequest);
        data.PreRelease.Should().Be("pull-7");
    }

    [Fact]
    public void CalculateBuildVersion_ForABranchThatIsNotAReleaseBranchIntoTheBaseBranch_Fails()
    {
        var act = () => Pr("feat/widget", "main").CalculateBuildVersion(Start(), _released, "main");

        act.Should().Throw<Exception>().WithMessage("*release branch*");
    }
}
