using System.Collections.Immutable;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Meta;

public class MetaFileContext
{
    private readonly List<IBuildAction> _actions = new List<IBuildAction>();
    private readonly List<string> _errors = new List<string>();
    public required ParsedMetaFile File { get; init; }

    public bool HasErrors => this._errors.Count > 0;
    public IReadOnlyCollection<string> Errors => this._errors.AsReadOnly();

    public bool HasActions => this._actions.Count > 0;
    public ImmutableArray<IBuildAction> Actions => [.. this._actions];
    public void AddError(string error) => this._errors.Add(error);

    /// <summary>Adds <paramref name="error"/> unless <paramref name="condition"/> holds, and returns the condition, so a run of requirements reads as a list and is checked with <see cref="HasErrors"/>.</summary>
    public bool Require(bool condition, string error)
    {
        if (!condition)
        {
            this.AddError(error);
        }

        return condition;
    }

    public void AddAction<T>(T action) where T : class, IBuildAction => this._actions.Add(action);

    public PackageInfo<T> GetPackageInfo<T>() where T : struct
    {
        if (!typeof(T).IsEnum)
        {
            throw new InvalidOperationException("typeof(T) must be an enum");
        }

        return this.File.Data.Get(
            "package",
            n => new PackageInfo<T>
            {
                Type = n.GetEnum<T>("contents"),
                Contents = n.GetString("contents"),
            }
        ) ?? new PackageInfo<T> { Type = null, Contents = null };
    }
}
