using System.Diagnostics.CodeAnalysis;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.Docker;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.DockerFile;
using Nuke.Playbook.Sbom;

namespace Nuke.Playbook.Docker.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DockerCli : IDockerCli
{
    // The official Syft image, pinned by digest (the digest of the multi-platform index of that version): a scan is made by the same code on every machine, and
    // a newer Syft is only picked up by changing this line. To update: `docker buildx imagetools inspect anchore/syft:<version>` and use its Digest.
    internal const string SyftImage = "anchore/syft:v1.57.2@sha256:e97e20b6e6d1699c60296b66ab337941724f9bd06ac279d893eda89601fc4b2a";

    private readonly IDockerSettingsProvider _settingsProvider;

    public DockerCli(IDockerSettingsProvider settingsProvider)
    {
        this._settingsProvider = settingsProvider;
    }

    public void Login(string username, string token, string registryName)
    {
        DockerTasks.DockerLogin(s =>
            s.SetUsername(username)
                .SetPassword(token)
                .SetServer(registryName)
                .DisableProcessOutputLogging()
        );
    }

    public void BuildAndLoad<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null) where T : DockerImage
    {
        DockerTasks.DockerBuildxBuild(s =>
            s.SetProcessAdditionalArguments("--provenance=false")
                .CombineWith(images,
                    (cfg, image) =>
                        cfg.CombineWith(image.Actions, (acfg, action) =>
                            {
                                var builder = new DockerFileBuilder(action, this._settingsProvider);
                                action.Configuring(action, builder, image.Version);
                                var localBase = resolveLocalBase?.Invoke(action);

                                return acfg
                                    .SetPath(action.RootDir ?? action.DockerFile.Parent)
                                    .SetFile(action.DockerFile)
                                    .SetTag(builder.GetTags())
                                    .AddBuildArg(builder.GetBuildArgs())
                                    .AddLabel(builder.GetLabels())
                                    .SetPush(false)
                                    .SetLoad(true)
                                    .SetCacheFrom(
                                        $"type=registry,ref={action.FullyQualifiedName}:cache"
                                    )
                                    .When(_ => !string.IsNullOrWhiteSpace(localBase),
                                        lb => lb.AddBuildArg($"base_image={localBase}"));
                            }
                        )
                )
        );
    }

    public void BuildAndPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null) where T : DockerImage
    {
        DockerTasks.DockerBuildxBuild(s =>
            s.SetProcessAdditionalArguments("--provenance=true")
                .CombineWith(images,
                    (cfg, image) =>
                        cfg.CombineWith(image.Actions, (acfg, action) =>
                            {
                                var builder = new DockerFileBuilder(action, this._settingsProvider);
                                action.Configuring(action, builder, image.Version);
                                var localBase = resolveLocalBase?.Invoke(action);

                                return acfg
                                        .SetPath(action.RootDir ?? action.DockerFile.Parent)
                                        .SetFile(action.DockerFile)
                                        .SetTag(builder.GetTags())
                                        .AddBuildArg(builder.GetBuildArgs())
                                        .AddLabel(builder.GetLabels())
                                        .SetPush(true)
                                        .SetLoad(false)
                                        // same ref as the build's cache-from, so the :cache tag actually
                                        // stays live and consistent instead of rotting unread. The cache is written as a
                                        // plain OCI image manifest, as registries reject buildkit's own index type
                                        .SetCacheTo($"type=registry,ref={action.FullyQualifiedName}:cache,mode=max,image-manifest=true,oci-mediatypes=true")
                                        .When(_ => !string.IsNullOrWhiteSpace(localBase),
                                            lb => lb.AddBuildArg($"base_image={localBase}"));
                            }
                        )
                )
        );
    }

    public void Retag(string sourceImage, IReadOnlyCollection<string> targetImages)
    {
        // imagetools copies in the registry, so the attestations that went up with the candidate stay with the release: a pull,
        // tag and push of the image would only take the manifest for this machine's platform
        var tags = string.Join(' ', targetImages.Select(image => $"--tag {image}"));
        DockerTasks.Docker($"buildx imagetools create {tags:r} {sourceImage}");
    }

    public void Pull(string image) => DockerTasks.DockerPull(s => s.SetName(image));

    public void Save(string image, AbsolutePath archive) => DockerTasks.Docker($"save {image:r} --output {archive}");

    public void GenerateSbom(AbsolutePath archive, AbsolutePath outputFile, string name, string version)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(outputFile);
        var folder = archive.Parent;
        if (!string.Equals(folder, outputFile.Parent, StringComparison.Ordinal))
        {
            throw new ArgumentException("The image archive and the file made from it have to be in the same folder, which is what the scanner is given", nameof(outputFile));
        }

        // the scanner sees only the folder holding the archive, and reads the archive file there: a saved image, so no daemon is needed (or reachable)
        var volume = $"{folder}:/work";
        // file entries are most of a scan (every file a package owns, with its digest), so they are left out; the packages are what a bill of materials is for
        DockerTasks.Docker($"run --rm --volume {volume} --env SYFT_FILE_METADATA_SELECTION=none {SyftImage:r} docker-archive:/work/{archive.Name:r} --output cyclonedx-json@{SbomFiles.SpecVersion:r}=/work/{outputFile.Name:r} --source-name {name} --source-version {version}");

        SbomFiles.Normalise(outputFile);
    }

    public void Tag(string sourceImage, string targetImage) => DockerTasks.DockerTag(s => s.SetSourceImage(sourceImage).SetTargetImage(targetImage));

    public void Push(string image) => DockerTasks.DockerPush(s => s.SetName(image));
}
