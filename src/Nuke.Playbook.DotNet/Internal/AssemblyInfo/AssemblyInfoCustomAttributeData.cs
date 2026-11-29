
namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal sealed class AssemblyInfoCustomAttributeData
{
    public required string Name { get; init; }
    public required string NameSpace { get; init; }
    public required object Value { get; init; }
    public bool UseRawValue { get; init; }
}
