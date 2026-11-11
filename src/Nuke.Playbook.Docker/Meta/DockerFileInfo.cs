using Nuke.Common.IO;

namespace Nuke.Playbook.Docker.Meta;

public record DockerFileInfo
{
    public required AbsolutePath File { get; init; }
    public required string ImageName { get; init; }
}
