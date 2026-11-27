namespace Nuke.Playbook.DotNet.Meta;

public record DotnetPublishInfo
{
    public bool? SelfContained { get; init; }
    public string? Runtime { get; init; }
    public string? TargetFramework { get; init; }
}
