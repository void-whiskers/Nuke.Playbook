using AwesomeAssertions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Internal;

namespace Nuke.Playbook.Tests.Internal;

public class TonePickerTests
{
    // any date that isn't the 19th of September - picked arbitrarily
    private static readonly DateTime _notTalkLikeAPirateDay = new(2026, 3, 12);

    [Theory]
    [InlineData(2023)]
    [InlineData(2024)]
    [InlineData(2026)]
    public void Pick_OnThe19thOfSeptember_AlwaysReturnsPirate(int year)
    {
        var utcNow = new DateTime(year, 9, 19, 13, 37, 0, DateTimeKind.Utc);

        // fed a handful of differently-seeded Random instances to prove the date check short-circuits
        // before the weighted pool (and its RNG draw) is ever consulted
        for (var seed = 0; seed < 5; seed++)
        {
            var tone = TonePicker.Pick(new Random(seed), utcNow);

            tone.Should().Be(Tone.Pirate);
        }
    }

    [Fact]
    public void Pick_GivenTheSameSeed_ProducesTheSameSequence()
    {
        // reuse a single seeded Random per sequence, mirroring how InternalBuildContext draws once per build
        var random1 = new Random(42);
        var sequence1 = Enumerable.Range(0, 50).Select(_ => TonePicker.Pick(random1, _notTalkLikeAPirateDay)).ToArray();

        var random2 = new Random(42);
        var sequence2 = Enumerable.Range(0, 50).Select(_ => TonePicker.Pick(random2, _notTalkLikeAPirateDay)).ToArray();

        sequence1.Should().Equal(sequence2);
    }

    [Fact]
    public void Pick_OnAnyOtherDay_NeverReturnsPirate()
    {
        var random = new Random(1234);

        var tones = Enumerable.Range(0, 10_000).Select(_ => TonePicker.Pick(random, _notTalkLikeAPirateDay));

        tones.Should().NotContain(Tone.Pirate);
    }

    [Fact]
    public void Pick_OnAnyOtherDay_DrawsAlienAndKlingonFarLessOftenThanTheRegularTones()
    {
        var random = new Random(1234);

        var counts = Enumerable.Range(0, 10_000)
            .Select(_ => TonePicker.Pick(random, _notTalkLikeAPirateDay))
            .GroupBy(tone => tone)
            .ToDictionary(g => g.Key, g => g.Count());

        var alienCount = counts.GetValueOrDefault(Tone.Alien);
        var klingonCount = counts.GetValueOrDefault(Tone.Klingon);
        var regularCount = counts.GetValueOrDefault(Tone.Regular);

        // weights are 30 (regular tones) vs 1 (Alien/Klingon) - expect roughly a 30x gap, assert a much
        // looser 10x margin so this isn't brittle if the weights are tweaked slightly later
        regularCount.Should().BeGreaterThan(alienCount * 10);
        regularCount.Should().BeGreaterThan(klingonCount * 10);

        // still expected to show up occasionally over 10,000 draws (~1 in 302) - not excluded like Pirate
        alienCount.Should().BeGreaterThan(0);
        klingonCount.Should().BeGreaterThan(0);
    }
}
