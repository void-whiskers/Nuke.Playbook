namespace Nuke.Playbook.DotNet.Action;

/// <summary>
/// A dotnet tool packed with dotnet pack. Everything about it being a tool (PackAsTool, ToolCommandName) is
/// set in the project file, so this is a <see cref="DotnetPack"/> that only differs in how it is described.
/// </summary>
public class DotnetTool : DotnetPack
{
    public override string Type { get; } = nameof(DotnetTool);
    public override string FriendlyType { get; } = "Dotnet Tool";
    public override string Emoji { get; } = "🔧";
}
