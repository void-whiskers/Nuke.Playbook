using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Component;

public class BuildActionsContextAndAction<T> where T : BuildAction
{
    public required BuildActionsContext Context { get; init; }
    public required T Action { get; init; }
}
