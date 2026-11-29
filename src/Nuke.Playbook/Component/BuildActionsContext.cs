using JetBrains.Annotations;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Meta;

namespace Nuke.Playbook.Component;

[PublicAPI]
public class BuildActionsContext
{
    private readonly List<string> _errors;

    public BuildActionsContext(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        this._errors = new List<string>(context.Errors);
        this.Actions = context.Actions;
        this.Item = new BuildItem(context.Actions)
        {
            ItemFolder = context.File.Directory,
            Name = context.File.Name,
        };
    }

    public BuildItem Item { get; }

    public bool HasActions => this.Actions.Count > 0;
    public IReadOnlyCollection<IBuildAction> Actions { get; }

    public bool HasErrors => this._errors.Count > 0;
    public IReadOnlyCollection<string> Errors => this._errors.AsReadOnly();


    public void AddError(string error) => this._errors.Add(error);
}
