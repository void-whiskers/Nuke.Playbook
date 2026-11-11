using Nuke.Common;

namespace Nuke.Playbook.Extension;

public interface ILint : IBase
{
    public Target Lint { get; }

    [Parameter("[Local Only] Apply fix (if available) to lint runs? (default:false)", Name = "LintFix")]
    public bool ApplyLintFixes => this.TryGetValue<bool?>(() => this.ApplyLintFixes) ?? false;
}
