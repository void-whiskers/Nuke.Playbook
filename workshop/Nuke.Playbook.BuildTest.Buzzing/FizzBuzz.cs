using System.Collections.Generic;
using System.Globalization;

namespace Nuke.Playbook.BuildTest.Buzzing;

internal static class FizzBuzz
{
    public static IEnumerable<string> Play(int count)
    {
        for (var number = 1; number <= count; number++)
        {
            yield return (number % 3, number % 5) switch
            {
                (0, 0) => "FizzBuzz",
                (0, _) => "Fizz",
                (_, 0) => "Buzz",
                _ => number.ToString(CultureInfo.InvariantCulture),
            };
        }
    }
}
