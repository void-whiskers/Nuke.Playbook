namespace Nuke.Playbook.Component;

public interface IVersionActions : IBuildComponent
{
    void ApplyVersioning(BuildVersioningContext context, bool secondPass = false);
}
