using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.TestHelpers;

/// <summary>What the plugins made of one meta file.</summary>
public sealed class MetaOutcome
{
    private readonly BuildActionsContext _context;

    public MetaOutcome(BuildActionsContext context)
    {
        this._context = context;
    }

    public AbsolutePath Folder => this._context.Item.ItemFolder;

    public string Name => this._context.Item.Name;

    public ImmutableArray<IBuildAction> Actions => this._context.Item.Actions;

    public IReadOnlyCollection<string> Errors => this._context.Errors;

    public bool HasErrors => this._context.HasErrors;

    public IEnumerable<T> Of<T>() where T : class, IBuildAction => this.Actions.OfType<T>();

    public T Only<T>() where T : class, IBuildAction => this.Of<T>().Single();
}
