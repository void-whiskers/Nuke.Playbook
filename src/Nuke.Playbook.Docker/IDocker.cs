using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.Cli.Internal;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Extension;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.Docker;

public interface IDocker : IPackage, ICompile, IPlaybookPlugin<IDocker>
{
    [Parameter("[Local Only] Enable docker push locally?")]
    public bool LocalDockerPush => this.TryGetValue<bool?>(() => this.LocalDockerPush) ?? false;

    [Parameter("Organisation name to be used in labels for images. Required in CI or with --localDockerPush or locally when docker is available [env:NUKE_DOCKERORG]")]
    public string? DockerOrg => this.TryGetValue(() => this.DockerOrg);

    [Parameter("Docker registry that will be pushed to. Must be lowercase! e.g ghcr.io/org. Required in CI or with --localDockerPush or locally when docker is available [env:NUKE_DOCKERREGISTRY]")]
    public string? DockerRegistry => this.TryGetValue(() => this.DockerRegistry);

    [Parameter("Docker username to login with - should be able to read the org. Required in CI or with --localDockerPush or locally when docker is available [env:NUKE_DOCKERUSERNAME]")]
    public string DockerUsername => this.TryGetValue<string?>(() => this.DockerUsername)
                                    ?? throw new InvalidOperationException("DockerUsername is required");

    [Parameter("Docker token to login with - should be able to read the org. Required in CI or with --localDockerPush or locally when docker is available [env:NUKE_DOCKERTOKEN]"), Secret]
    public string DockerToken => this.TryGetValue<string?>(() => this.DockerToken)
                                 ?? throw new InvalidOperationException("DockerToken is required");

    [Parameter("Additional Docker tags to add to any pushed images, comma seperated. Optional in CI or with --localDockerPush or locally when docker is available [env: NUKE_DOCKERTAGS]",
        Separator = ",")]
#pragma warning disable CA1819
    public string[] DockerTags => this.TryGetValue<string[]?>(() => this.DockerTags) ?? [];
#pragma warning restore CA1819

    [Parameter("[Local only] Scan docker images for vulnerabilities locally? Only for a build that has a scanner added, which scans in CI always (default: false)", Name = "localDockerScan")]
    public bool LocalDockerScan => this.TryGetValue<bool?>(() => this.LocalDockerScan) ?? false;

    [Parameter(
        "The least serious vulnerability, found in an image by a scanner, that fails the build: negligible, low, medium, high or critical, or none to only report what is found. Without it a critical vulnerability fails the build. Only a vulnerability that has a fix does [env:NUKE_DOCKERSCANFAILON]",
        Name = "dockerScanFailOn")]
    public string? DockerScanFailOn => this.TryGetValue<string?>(() => this.DockerScanFailOn);

    /// <summary>Whether docker is installed and its daemon answers on this machine. Asked once per build.</summary>
    public bool DockerAvailable => DockerAvailability.IsAvailable;

    public bool CanRunDockerLocally => this.DecideLocalDocker().Enabled;

    // a build server is not skipped like a developer machine: a docker target that runs there needs docker, and says so rather than failing inside the docker CLI
    internal void RequireDockerInCi()
    {
        if (this.IsServerBuild && !this.DockerAvailable)
        {
            throw new InvalidOperationException("Docker is required to build and publish images on a build server, but it is not available on this machine. Install or start docker on the runner");
        }
    }

    internal LocalDockerDecision DecideLocalDocker() =>
        LocalDockerPolicy.Decide(this.IsServerBuild, this.LocalDockerPush, () => this.DockerAvailable);

    public Target DockerLogin =>
        _ =>
            _.Extends(this.Setup)
                // only to work in docker (build, push or promote): not for a build with no images, and not for the versioning pull request, which only records a version
                .OnlyWhenDockerImagesNeedTheRegistry()
                .OnlyWhenNotAVersioningPullRequest()
                .OnlyWhenRunningInCi(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.Login(this.DockerUsername, this.DockerToken);
                });

    public Target DockerBuildBaseImages =>
        _ =>
            _.Extends(this.Compile)
                .OnlyWhenChangedDockerImages()
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.BuildBaseImages(forPush: this.IsServerBuild || this.LocalDockerPush);
                });

    public Target DockerBuildAppImages =>
        _ =>
            _.Extends(this.Package)
                .OnlyWhenChangedDockerImages()
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.BuildAppImages(forPush: this.IsServerBuild || this.LocalDockerPush);
                });

    // In the stage between packaging and publishing: the images are built and loaded by now, and not yet pushed. Each image is looked at on its own, so that only one is
    // on the disk at once: a release candidate makes its bill of materials (collected into the SBOM package), and every scanner the build has scans it when this
    // build changed it (CI always, locally with --localDockerScan). A scanner is a plugin of its own, and a build with none has no scan.
    public Target DockerImageChecks =>
        _ =>
            _.Extends(this.Sbom)
                // a target that extends a stage runs after that stage's own target, nothing more: the image has to be built before it is saved, and pushed after
                .After(this.DockerBuildAppImages)
                .After(this.DockerLogin)
                .Before(this.DockerPublishImages)
                .OnlyWhenImagesAreChecked(this)
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.CheckImages(makeSboms: Targets.SbomsAreMade(this), scan: DockerTargetExtensions.ImagesAreScanned(this));
                });

    public Target DockerPublishImages =>
        _ =>
            _.Extends(this.Publish)
                .OnlyWhenChangedDockerImages()
                .OnlyWhenDockerCanPush(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.PublishImages();
                });

    public Target DockerPromote =>
        _ =>
            _.Extends(this.Promotion)
                .After(this.DockerLogin)
                .OnlyWhenChangedDockerImages()
                .OnlyWhenDockerCanPush(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.Promote();
                });

    // A release checks every image of the repository, promoted or not: every scanner the build has scans it (CI always, locally with --localDockerScan), and its bill of
    // materials is made when the candidate pushed no package to take them from. The results go on the GitHub release.
    public Target DockerReleaseChecks =>
        _ =>
            _.Extends(this.Promotion)
                // the images are pulled at their release tags, which promotion gives them
                .After(this.DockerPromote)
                .After(this.DockerLogin)
                .OnlyWhenReleaseImagesAreChecked(this)
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.CheckReleaseImages(makeSboms: Targets.SbomsAreRemade(), scan: DockerTargetExtensions.ImagesAreScanned(this));
                });

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<IDocker>.Register(Container container, IPluginContext pluginContext)
    {
        DockerSettings? settings = null;
        var local = this.DecideLocalDocker();
        if (local.Unavailable)
        {
            Log.Warning("Docker is not available on this machine, so docker images will not be built or pushed. Install or start docker to build them locally");
        }

        if (this.IsServerBuild || local.Enabled)
        {
            var hint = local.AutoDetected
                ? ". Docker was found on this machine, so local builds build docker images and need these settings"
                : string.Empty;
            var registry = (this.DockerRegistry ??
                            throw new InvalidOperationException($"Docker Registry is required when running in CI or with --localDockerPush or locally when docker is available{hint}"))
                .Replace("https://", string.Empty, StringComparison.Ordinal);
            var org = this.DockerOrg ??
                      throw new InvalidOperationException($"Docker Org is required when running in CI or with --localDockerPush or locally when docker is available{hint}");
            var split = registry.Split("/", StringSplitOptions.RemoveEmptyEntries);

            var buildTimeTags = this.DockerTags.ToHashSet(StringComparer.Ordinal);
            if (this.IsLocalBuild)
            {
                buildTimeTags.Add("desk");
            }

            settings = new DockerSettings
            {
                PushRegistry = registry,
                RegistryName = split[0],
                RepositoryName = split[1],
                Org = org,
                BuildTimeTags = buildTimeTags,
            };
            container.RegisterInstance(settings);

            Log.Debug("Docker will push to the following registry: {registry}", settings.PushRegistry);
            Log.Debug("Docker will push the following additional tags: {buildTimeTags}",
                string.Join(',', settings.BuildTimeTags));
        }

        // always registered, unlike DockerSettings above - DockerImage (and every
        // component that constructs one) needs this resolvable even on a build that
        // never actually touches Docker; the "not configured" error only fires if/when
        // something reads .Settings, same as the old DockerContext getters did.
        container.RegisterInstance<IDockerSettingsProvider>(new DockerSettingsProvider(settings));
        container.Register<IDockerArtifactNamer, DockerArtifactNamer>();
        container.Register<IDockerImageResolver, DockerImageResolver>();

        container.Register<IDockerCli, DockerCli>();
        container.Register<ILocalBaseImageResolver, LocalBaseImageResolver>();
        container.RegisterSingleton<IImageArchives, ImageArchives>();
        container.RegisterInstance(DockerScanSettings.From(this.DockerScanFailOn));
        // the scanners are plugins of their own, which add themselves to the container's collection of them
        container.RegisterInstance<IDockerScannerSource>(new DockerScannerSource(container));
        container.Register<IDockerService, DockerService>();
        container.Collection.Append<IBuildComponent, DockerComponent>();

        Log.Debug("Docker Component added");
    }
}
