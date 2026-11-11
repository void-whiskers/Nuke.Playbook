using AwesomeAssertions;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Customisation;

// Which kind of art a build gets, and how a gallery answers for it and for a failed build.
public class ArtChoicesTests
{
    // The surprises are chance events, so they are tested by measuring them: sweep the dice the gallery is given - every roll, a long run of
    // build numbers - and compare how often a surprise lands with the odds the gallery itself declares, not with numbers copied from it.
    private const int Rolls = 1000;
    private static readonly Version _minor = new(1, 2, 0);
    private static readonly Version _patch = new(1, 1, 1);

    // long enough that even the rarest surprise (a failed build's) lands a couple of hundred times, however rare the gallery makes it: its odds
    // are one in FailureRarity times those of a successful build's, which are a few in a hundred
    private static int BuildNumbers => 3000 * Odds.FailureOdds;

    // an ordinary day, an ordinary build number, a roll that wins nothing
    private static ArtContext Context(ArtChoice choice = ArtChoice.Standard, bool succeeding = true, int month = 6, int day = 15, bool local = false, int buildNumber = 1, double luck = 0.9) =>
        new()
        {
            Choice = choice,
            Succeeding = succeeding,
            Now = new DateTimeOffset(2026, month, day, 12, 0, 0, TimeSpan.Zero),
            IsLocalBuild = local,
            BuildNumber = buildNumber,
            Luck = luck,
        };

    [Theory]
    [InlineData(BuildType.Branch, ArtChoice.Standard)]
    [InlineData(BuildType.PullRequest, ArtChoice.Standard)]
    [InlineData(BuildType.ReleaseCandidate, ArtChoice.Standard)]
    [InlineData(BuildType.VersioningPullRequest, ArtChoice.ReleaseNotes)]
    [InlineData(BuildType.Release, ArtChoice.Release)]
    [InlineData(BuildType.HotFixBump, ArtChoice.HotfixBump)]
    [InlineData(BuildType.MajorBump, ArtChoice.MajorBump)]
    public void ABuild_GetsTheChoiceOfItsType(BuildType buildType, ArtChoice expected)
    {
        ArtChoices.For(buildType, _minor).Should().Be(expected);
    }

    [Fact]
    public void AReleaseWithAPatchNumber_IsAHotfix()
    {
        ArtChoices.For(BuildType.Release, _patch).Should().Be(ArtChoice.Hotfix);
    }

    [Fact]
    public void APatchNumberOnABuildThatIsNotARelease_ChangesNothing()
    {
        ArtChoices.For(BuildType.ReleaseCandidate, _patch).Should().Be(ArtChoice.Standard);
    }

    [Fact]
    public void EveryBuildType_HasArt()
    {
        foreach (var buildType in Enum.GetValues<BuildType>())
        {
            var choose = () => ArtChoices.For(buildType, _minor);

            choose.Should().NotThrow($"{buildType} needs art");
        }
    }

    [Fact]
    public void AGallery_AnswersEachChoiceWithItsOwnArt()
    {
        var gallery = new NamedGallery();

        Enum.GetValues<ArtChoice>().ToDictionary(choice => choice, choice => gallery.Choose(Context(choice, true))).Should().Equal(new Dictionary<ArtChoice, string>
        {
            [ArtChoice.Standard] = "standard",
            [ArtChoice.Release] = "release",
            [ArtChoice.MajorBump] = "major-bump",
            [ArtChoice.HotfixBump] = "hotfix-bump",
            [ArtChoice.Hotfix] = "hotfix",
            [ArtChoice.ReleaseNotes] = "release-notes",
        });
    }

    [Fact]
    public void AGallery_AnswersEveryChoiceOfAFailedBuildWithTheFailureArt()
    {
        var gallery = new NamedGallery();

        Enum.GetValues<ArtChoice>().Select(choice => gallery.Choose(Context(choice, false))).Should().AllBe("failure");
    }

    [Fact]
    public void AGallery_CanChooseDifferently()
    {
        var gallery = new ReleaseNotesEverywhereGallery();

        gallery.Choose(Context(ArtChoice.Standard, true)).Should().Be("release-notes");
        gallery.Choose(Context(ArtChoice.Release, false)).Should().Be("release-notes");
    }

    [Fact]
    public void AGallery_AnswersAChoiceItDoesNotKnowWithItsUnknownArt()
    {
        new NamedGallery().Choose(Context((ArtChoice)999, true)).Should().Be("unknown");
        Odds.Instance.Choose(Context((ArtChoice)999, true)).Should().Be(Odds.Instance.Unknown);
    }

    private static IEnumerable<double> EvenRolls() => Enumerable.Range(0, Rolls).Select(i => (i + 0.5) / Rolls);

    private static IEnumerable<int> Builds() => Enumerable.Range(1, BuildNumbers);

    private static string Everyday(ArtChoice choice, bool succeeding) => Odds.Instance.Choose(Context(choice, succeeding, buildNumber: 0));

    private static int BirthdayArts(bool succeeding, int month, int day) =>
        EvenRolls().Count(luck => string.Equals(Odds.Instance.Choose(Context(ArtChoice.Standard, succeeding, month, day, luck: luck)), ArtGallery.BirthdayWill, StringComparison.Ordinal));

    // how many of a long run of builds get something other than the art they would otherwise have had
    private static int Surprises(bool succeeding, bool local = false)
    {
        var everyday = Everyday(ArtChoice.Standard, succeeding);
        return Builds().Count(number => !string.Equals(Odds.Instance.Choose(Context(ArtChoice.Standard, succeeding, local: local, buildNumber: number)), everyday, StringComparison.Ordinal));
    }

    [Fact]
    public void OnTheBirthday_ASuccessfulBuildGetsTheBirthdayArtAsOftenAsTheGalleryGivesItself()
    {
        var share = BirthdayArts(succeeding: true, month: 1, day: 31) / (double)Rolls;

        share.Should().BeApproximately(Odds.BirthdayOdds, 1.0 / Rolls);
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 1)]
    [InlineData(12, 31)]
    public void OnAnyOtherDay_NoBuildGetsTheBirthdayArt(int month, int day)
    {
        BirthdayArts(succeeding: true, month, day).Should().Be(0);
    }

    [Fact]
    public void OnTheBirthday_AFailedBuildNeverGetsTheBirthdayArt()
    {
        BirthdayArts(succeeding: false, month: 1, day: 31).Should().Be(0);
    }

    [Fact]
    public void OnABuildServer_ASuccessfulBuildNowAndThenGetsOneOfTheTwoBuildNumberSurprises()
    {
        var arts = Builds().Select(number => Odds.Instance.Choose(Context(ArtChoice.Standard, true, buildNumber: number))).ToHashSet(StringComparer.Ordinal);

        arts.Should().BeEquivalentTo([ArtGallery.Default.AsciiArt, ArtGallery.WillRocks, ArtGallery.Brogle]);
        Surprises(succeeding: true).Should().BeInRange(1, BuildNumbers / 4, "a surprise is the exception");
    }

    [Fact]
    public void OnADevelopersMachine_NoBuildGetsABuildNumberSurprise()
    {
        Surprises(succeeding: true, local: true).Should().Be(0);
    }

    [Fact]
    public void ABuildWithNoBuildNumber_GetsNoBuildNumberSurprise()
    {
        Odds.Instance.Choose(Context(ArtChoice.Standard, true, buildNumber: 0)).Should().Be(ArtGallery.Default.AsciiArt);
    }

    [Fact]
    public void AFailedBuild_GetsASurpriseTheFailureRarityTimesAsRarelyAsASuccessfulOne()
    {
        var succeeded = Surprises(succeeding: true);
        var failed = Surprises(succeeding: false);

        failed.Should().BeGreaterThan(0, "a failed build can still be lucky");
        ((double)succeeded / failed).Should().BeApproximately(Odds.FailureOdds, Odds.FailureOdds * 0.05);
        Builds().Select(number => Odds.Instance.Choose(Context(ArtChoice.Standard, false, buildNumber: number))).ToHashSet(StringComparer.Ordinal)
            .Should().BeEquivalentTo([ArtGallery.Default.FailureAsciiArt, ArtGallery.WillRocks, ArtGallery.Brogle], "a failure is never given the birthday art");
    }

    [Theory]
    [InlineData(ArtChoice.Release)]
    [InlineData(ArtChoice.MajorBump)]
    [InlineData(ArtChoice.HotfixBump)]
    [InlineData(ArtChoice.Hotfix)]
    [InlineData(ArtChoice.ReleaseNotes)]
    public void TheSurprisesAreOnlyForTheEverydayBanner(ArtChoice choice)
    {
        // on the birthday, with the best possible roll, through a long run of builds
        var arts = Builds().Select(number => Odds.Instance.Choose(Context(choice, true, 1, 31, buildNumber: number, luck: 0.0))).ToHashSet(StringComparer.Ordinal);

        arts.Should().BeEquivalentTo([Everyday(choice, succeeding: true)]);
    }

    // the gallery as it is, with the odds it works to made visible
    private sealed class Odds : ArtGallery
    {
        public static Odds Instance { get; } = new();

        public static double BirthdayOdds => BirthdayChance;

        public static int FailureOdds => FailureRarity;
    }

    private class NamedGallery : ArtGallery
    {
        public override string AsciiArt => "standard";

        public override string ReleaseAsciiArt => "release";

        public override string MajorBumpAsciiArt => "major-bump";

        public override string HotfixBumpAsciiArt => "hotfix-bump";

        public override string HotfixAsciiArt => "hotfix";

        public override string ReleaseNotesAsciiArt => "release-notes";

        public override string FailureAsciiArt => "failure";

        public override string Unknown => "unknown";
        protected override string? Surprise(ArtContext context) => null;
    }

    private sealed class ReleaseNotesEverywhereGallery : NamedGallery
    {
        public override string Choose(ArtContext context) => this.ReleaseNotesAsciiArt;
    }
}
