using Nuke.Common;

namespace Nuke.Playbook.Extension;

/// <summary>
/// Which targets have been .Extends()'d, and which are voidable/voided - bookkeeping for
/// Targets.HasSubTargets/Voidable/Prevent. Real per-build instance state (see IBase.TargetGraphState)
/// rather than static fields on Targets itself, which used to hold this directly - a plain static
/// class holding mutable HashSets is exactly the "static logic/properties" this whole rework has
/// been eliminating everywhere else, and it would leak across builds/tests run in the same process
/// since nothing ever reset it. Constructed fresh by IBase.Bootstrap(), same lifetime as the
/// container itself.
/// </summary>
internal sealed class TargetGraphState
{
    private readonly HashSet<Target> _extended = new();
    private readonly HashSet<Target> _voidable = new();
    private readonly HashSet<Target> _voided = new();

    public bool HasSubTargets(Target target) => this._extended.Contains(target) && !this._voided.Contains(target);

    public void Extended(Target target) => this._extended.Add(target);

    public void Voidable(Target target) => this._voidable.Add(target);

    public void Prevent(Target target)
    {
        if (this._voidable.Contains(target))
        {
            this._voided.Add(target);
            return;
        }

        throw new InvalidOperationException(
            "Cannot void component '{component}' because it is not allowed to be voided."
        );
    }
}
