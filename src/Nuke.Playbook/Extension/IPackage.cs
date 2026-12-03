using Nuke.Common;

namespace Nuke.Playbook.Extension;

public interface IPackage : IBase
{
    public Target Package { get; }
    public Target Sbom { get; }
    public Target Publish { get; }
}
