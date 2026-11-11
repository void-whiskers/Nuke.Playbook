using JetBrains.Annotations;
using Nuke.Common.IO;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Component;

[PublicAPI]
public class VersionedBuildItemBase
{
    public required AbsolutePath ItemFolder { get; init; }
    public required VersionSet Version { get; init; }

    public required string Name { get; init; }
}
