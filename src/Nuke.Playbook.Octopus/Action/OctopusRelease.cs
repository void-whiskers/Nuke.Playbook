using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Octopus.Action;

public class OctopusRelease : BuildAction
{
    public override string Type => nameof(OctopusRelease);

    public required string ProjectName { get; init; }

    /// <summary>The Octopus Space this project lives in, read from the "space" key in the [octopus] table.</summary>
    public required string Space { get; init; }
}
