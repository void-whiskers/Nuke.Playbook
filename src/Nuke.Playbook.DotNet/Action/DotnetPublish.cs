namespace Nuke.Playbook.DotNet.Action;

public class DotnetPublish : DotnetAction
{
    public override string Type { get; } = nameof(DotnetPublish);
    public required bool SelfContained { get; init; }
    public string? Runtime { get; init; }
    public required string TargetFramework { get; init; }
}
