using Nuke.Common;

namespace Nuke.Playbook.Extension;

public interface ITest : IBase
{
    public Target Test { get; }
    public Target PostTest { get; }

    [Parameter("Clean testing temp dirs or leave behind (default: true) [env:NUKE_CLEANTEST]", Name = "CleanTest")]
    public bool CleanTestDirectory => this.TryGetValue<bool?>(() => this.CleanTestDirectory) ?? true;
}
