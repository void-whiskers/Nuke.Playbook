namespace Nuke.Playbook.Component;

public interface IValidateActions : IBuildComponent
{
    Task ValidateActionsAsync(BuildActionValidationContext context);
}
