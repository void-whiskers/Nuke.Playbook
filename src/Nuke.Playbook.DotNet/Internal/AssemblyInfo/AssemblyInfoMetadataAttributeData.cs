
namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal sealed class AssemblyInfoMetadataAttributeData
{
    public const string AttributeName = "AssemblyMetadata";
    public required string Key { get; init; }
    public string NameSpace { get; } = "System.Reflection";
    public required string Value { get; init; }
}
