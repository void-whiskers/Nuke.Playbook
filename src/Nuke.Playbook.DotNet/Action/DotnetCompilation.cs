namespace Nuke.Playbook.DotNet.Action;

public class DotnetCompilation : DotnetAction
{
    public override string Type { get; } = nameof(DotnetCompilation);
    public required bool Versioned { get; init; }
}
