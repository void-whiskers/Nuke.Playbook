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

    public void BuildAndLoad<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null) where T : DockerImage =>
        this.Build(images, resolveLocalBase, provenance: false, writeCache: false);

    public void BuildAndLoadForPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase, bool provenance) where T : DockerImage =>
        this.Build(images, resolveLocalBase, provenance, writeCache: true);

    public void PushLoaded<T>(IReadOnlyCollection<VersionedBuildItem<T>> images) where T : DockerImage
    {
        ArgumentNullException.ThrowIfNull(images);
        foreach (var image in images)
        {
            foreach (var action in image.Actions)
            {
                var builder = new DockerFileBuilder(action, this._settingsProvider);
                action.Configuring(action, builder, image.Version);
                foreach (var tag in builder.GetTags())
                {
                    DockerTasks.DockerPush(s => s.SetName(tag));
                }
            }
        }
    }

    public bool UsesContainerdImageStore() =>
        DockerTasks.Docker($"info --format \"{{{{.DriverStatus}}}}\"", logOutput: false, logInvocation: false)
            .Any(o => o.Type == OutputType.Std && o.Text.Contains("io.containerd", StringComparison.Ordinal));

    private void Build<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase, bool provenance, bool writeCache) where T : DockerImage
    {
        DockerTasks.DockerBuildxBuild(s =>
            s.SetProcessAdditionalArguments(provenance ? "--provenance=true" : "--provenance=false")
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
                                    // same ref as cache-from, so the :cache tag stays live and consistent instead of rotting unread. The cache is written as a
                                    // plain OCI image manifest, as registries reject buildkit's own index type
                                    .When(_ => writeCache, c => c.SetCacheTo($"type=registry,ref={action.FullyQualifiedName}:cache,mode=max,image-manifest=true,oci-mediatypes=true"))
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

    // not {image:r}: a raw value is treated as a secret, and the build's log shows it as [REDACTED]
    public void Save(string image, AbsolutePath archive) => DockerTasks.Docker($"save {image} --output {archive}");

    public void GenerateSbom(AbsolutePath archive, AbsolutePath outputFile, string name, string version)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(outputFile);

        // the scanner sees the folder holding the archive (read only) and the folder it writes to, and reads the archive file there: a saved image, so no daemon is
        // needed (or reachable)
        var input = $"{archive.Parent}:/in:ro";
        var output = $"{outputFile.Parent}:/out";
        // file entries are most of a scan (every file a package owns, with its digest), so they are left out; the packages are what a bill of materials is for
        DockerTasks.Docker($"run --rm --volume {input} --volume {output} --env SYFT_FILE_METADATA_SELECTION=none {SyftImage:r} docker-archive:/in/{archive.Name:r} --output cyclonedx-json@{SbomFiles.SpecVersion:r}=/out/{outputFile.Name:r} --source-name {name} --source-version {version}");

        SbomFiles.Normalise(outputFile);
    }

    public void Tag(string sourceImage, string targetImage) => DockerTasks.DockerTag(s => s.SetSourceImage(sourceImage).SetTargetImage(targetImage));

    public void Push(string image) => DockerTasks.DockerPush(s => s.SetName(image));
}
