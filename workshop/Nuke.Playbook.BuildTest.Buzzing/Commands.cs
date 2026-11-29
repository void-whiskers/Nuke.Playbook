using System;

namespace Nuke.Playbook.BuildTest.Buzzing;

internal static class Commands
{
    /// <summary>Plays fizzbuzz, one number per line.</summary>
    /// <param name="count">-c, how many numbers to play.</param>
    public static void Play(int count = 15)
    {
        foreach (var line in FizzBuzz.Play(count))
        {
            Console.WriteLine(line);
        }
    }
}
