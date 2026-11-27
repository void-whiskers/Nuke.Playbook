namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal class CSharpAssemblyInfo : AssemblyInfoCreatorData
{
    public CSharpAssemblyInfo(AssemblyInfoSettings settings) : base(settings, false)
    {
    }

    public override string AttributeFormat { get; } = "[assembly: {0}]";
    public override string AttributeWithValueFormat { get; } = "[assembly: {0}({1})]";
    public override string AttributeWithKeyValueFormat { get; } = "[assembly: {0}({1}, {2})]";
    public override string Comment { get; } = "//";
    public override string UsingFormat { get; } = "using {0};";
}
