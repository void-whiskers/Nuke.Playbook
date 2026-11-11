namespace Nuke.Playbook.Component.Actions;

public abstract class BuildAction : IBuildAction
{
    public abstract string Type { get; }
}
