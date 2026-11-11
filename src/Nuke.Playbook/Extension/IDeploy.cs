using Nuke.Common;

namespace Nuke.Playbook.Extension;

public interface IDeploy : IBase
{
    public Target Deploy { get; }
}
