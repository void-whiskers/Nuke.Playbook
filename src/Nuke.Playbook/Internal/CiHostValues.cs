using Nuke.Playbook.Exceptions;

namespace Nuke.Playbook.Internal;

/// <summary>Nuke types every CI host property as nullable; the ones a pull request build needs are present on a real pull request build.</summary>
internal static class CiHostValues
{
    public static string Required(string? value, string description) =>
        value ?? throw new BuildConfigurationException($"The CI host did not provide {description}, which a pull request build needs");

    public static T Required<T>(T? value, string description)
        where T : struct =>
        value ?? throw new BuildConfigurationException($"The CI host did not provide {description}, which a pull request build needs");
}
