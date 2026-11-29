using Nuke.Common;
using Nuke.Playbook.DotNet.EntityFramework.Component;
using Nuke.Playbook.Extension;

namespace Nuke.Playbook.DotNet.EntityFramework;

public static class EntityFrameworkTargetExtensions
{
    public static ITargetDefinition OnlyWhenEfContextsToGenerate(this ITargetDefinition targetDefinition)
    {
        ArgumentNullException.ThrowIfNull(targetDefinition);

        return targetDefinition.OnlyWhenHasAction<ContextGeneration>(c => c.BuildItems.OnlyChanged().WithAction<ContextGeneration>(), "has ef contexts to generate");
    }
}
