using Nuke.Common;

namespace Nuke.Playbook.Extension;

public interface ICompile : IBase
{
    public Target PreCompile { get; }
    public Target Compile { get; }
}
