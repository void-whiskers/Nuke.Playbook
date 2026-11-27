using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Meta;
using Nuke.Playbook.File;
using Nuke.Playbook.Meta;

namespace Nuke.Playbook.Docker.Internal;

// public (not internal) because the test harnesses of the plugins that build images construct the real one, and the plugins' test projects are not allowed to see this assembly's internals
public sealed class DockerImageResolver : IDockerImageResolver
{
    private readonly IBuildContext _buildContext;
    private readonly IDockerArtifactNamer _dockerArtifactNamer;
    private readonly IFileSystem _fileSystem;

    public DockerImageResolver(IDockerArtifactNamer dockerArtifactNamer, IBuildContext buildContext, IFileSystem fileSystem)
    {
        this._dockerArtifactNamer = dockerArtifactNamer;
        this._buildContext = buildContext;
        this._fileSystem = fileSystem;
    }

    public DockerMeta? Read(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var info = context.File.Data.Get(
            "docker",
            n => new DockerInfo
            {
                Tags = n.GetStringList("tags") ?? [],
                Labels = n.GetStringList("labels") ?? [],
                BuildArgs = n.GetStringList("buildArgs") ?? [],
                LocalBase = n.GetString("localBaseImage"),
                // Nuke leaves HttpsUrl null only when the repository has no remote, and the build is not usable without one
                Repository = this._buildContext.GitRepository.HttpsUrl!.Replace(".git", string.Empty, StringComparison.Ordinal),
            });
        if (info == null)
        {
            return null;
        }

        var files = this._fileSystem.GlobFiles(context.File.Directory, "*.dockerfile")
            .Select(f => new DockerFileInfo
            {
                File = f,
                ImageName = string.IsNullOrEmpty(f.NameWithoutExtension) ? context.File.Name : f.NameWithoutExtension,
            })
            .ToArray();

        return new DockerMeta { Info = info, Files = files };
    }

    public DockerFileInfo? SingleDockerFile(MetaFileContext context, DockerMeta docker, string package)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(docker);
        if (docker.Files.Count == 1)
        {
            return docker.Files.Single();
        }

        context.AddError(docker.Files.Count > 1
            ? $"Multiple docker images found for this {package}"
            : $"Unable to locate a docker image for this {package}");
        return null;
    }

    public ApplicationImage CreateApplicationImage(DockerMeta docker, DockerFileInfo dockerFile, AbsolutePath? rootDir = null, DockerImageConfiguration? configuring = null)
    {
        ArgumentNullException.ThrowIfNull(docker);
        ArgumentNullException.ThrowIfNull(dockerFile);
        return new ApplicationImage
        {
            DockerFile = dockerFile.File,
            Name = dockerFile.ImageName,
            BuildArgs = docker.Info.BuildArgs,
            Labels = docker.Info.Labels,
            RepositoryUrl = docker.Info.Repository,
            Tags = docker.Info.Tags,
            LocalBase = docker.Info.LocalBase,
            RootDir = rootDir,
            Configuring = configuring ?? DockerImage.DefaultConfiguration,
            ArtifactName = this._dockerArtifactNamer.NameFor(dockerFile.ImageName),
        };
    }

    public BaseImage CreateBaseImage(DockerMeta docker, DockerFileInfo dockerFile)
    {
        ArgumentNullException.ThrowIfNull(docker);
        ArgumentNullException.ThrowIfNull(dockerFile);
        return new BaseImage
        {
            DockerFile = dockerFile.File,
            Name = dockerFile.ImageName,
            BuildArgs = docker.Info.BuildArgs,
            Labels = docker.Info.Labels,
            RepositoryUrl = docker.Info.Repository,
            Tags = docker.Info.Tags,
            ArtifactName = this._dockerArtifactNamer.NameFor(dockerFile.ImageName),
        };
    }
}
