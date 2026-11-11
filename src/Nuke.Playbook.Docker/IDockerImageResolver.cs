using Nuke.Common.IO;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Meta;
using Nuke.Playbook.Meta;

namespace Nuke.Playbook.Docker;

/// <summary>
/// Reads a meta file's <c>[docker]</c> table and dockerfiles and makes the image actions from them, for every component that builds a docker image
/// (docker, dotnet executables, sql databases), so each is not left to repeat the same lookups, errors and object initialisers.
/// </summary>
public interface IDockerImageResolver
{
    /// <summary>The <c>[docker]</c> table and the <c>*.dockerfile</c> files next to the meta file, or null when the meta file has no <c>[docker]</c> table.</summary>
    DockerMeta? Read(MetaFileContext context);

    /// <summary>
    /// The one dockerfile of a package that is built as exactly one image. Adds an error naming <paramref name="package"/> (e.g. "sql project") and returns null
    /// when there are none or several.
    /// </summary>
    DockerFileInfo? SingleDockerFile(MetaFileContext context, DockerMeta docker, string package);

    ApplicationImage CreateApplicationImage(DockerMeta docker, DockerFileInfo dockerFile, AbsolutePath? rootDir = null, DockerImageConfiguration? configuring = null);

    BaseImage CreateBaseImage(DockerMeta docker, DockerFileInfo dockerFile);
}
