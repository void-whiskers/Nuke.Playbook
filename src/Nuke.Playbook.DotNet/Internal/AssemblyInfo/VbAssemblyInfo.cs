namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

internal class VbAssemblyInfo : AssemblyInfoCreatorData
{
    public VbAssemblyInfo(AssemblyInfoSettings settings) : base(settings, true)
    {
    }

    public override string AttributeFormat { get; } = "<Assembly: {0}>";
    public override string AttributeWithValueFormat { get; } = "<Assembly: {0}({1})>";
    public override string AttributeWithKeyValueFormat { get; } = "<Assembly: {0}({1}, {2})>";
    public override string Comment { get; } = "'";
    public override string UsingFormat { get; } = "Imports {0}";
}
