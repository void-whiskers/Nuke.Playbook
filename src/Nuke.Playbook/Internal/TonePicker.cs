using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Context;

namespace Nuke.Playbook.Internal;

/// <summary>
/// Picks the <see cref="Tone"/> used for the automated PR comments. Takes <see cref="Random"/> and the
/// current UTC time as parameters (rather than reaching for <see cref="Random.Shared"/>/<see cref="DateTime.UtcNow"/>
/// itself) so the selection is deterministic and testable given a seeded <see cref="Random"/> and a fixed date.
/// </summary>
internal static class TonePicker
{
    private const int DefaultWeight = 30;

    // most tones are equally likely - Alien, Klingon and Tina are far less common, and Pirate is excluded
    // from the pool entirely below (it only ever appears on the 19th of September)
    private static readonly IReadOnlyDictionary<Tone, int> _weights = new Dictionary<Tone, int>
    {
        [Tone.Alien] = 1,
        [Tone.Klingon] = 1,
        [Tone.Tina] = 1,
    };

    [SuppressMessage("Security", "CA5394", Justification = "Picking a random comment tone, not a security-sensitive value")]
    internal static Tone Pick(Random random, DateTime utcNow)
    {
        // 19th of September is International Talk Like a Pirate Day - Pirate takes over completely for the
        // day and is excluded from the normal rotation the rest of the year
        if (utcNow is { Month: 9, Day: 19 })
        {
            return Tone.Pirate;
        }

        var pool = Enum.GetValues<Tone>()
            .Where(tone => tone != Tone.Pirate)
            .SelectMany(tone => Enumerable.Repeat(tone, _weights.GetValueOrDefault(tone, DefaultWeight)))
            .ToArray();

        return pool[random.Next(pool.Length)];
    }
}
