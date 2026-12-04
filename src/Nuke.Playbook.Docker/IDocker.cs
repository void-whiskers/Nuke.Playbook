using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker.Cli;
using Nuke.Playbook.Docker.Cli.Internal;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Docker.Scanning;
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

    [Parameter("The least serious vulnerability, found in an image by a scanner, that fails the build: negligible, low, medium, high or critical. Without it what is found is only reported [env:NUKE_DOCKERSCANFAILON]",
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
                    s.BuildBaseImages();
                });

    public Target DockerBuildAppImages =>
        _ =>
            _.Extends(this.Package)
                .OnlyWhenChangedDockerImages()
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.BuildAppImages();
                });

    // In the stage between packaging and publishing: the images are built and loaded by now, and not yet pushed. A release candidate's bill of materials of each
    // image is made here, to be collected into the SBOM package.
    public Target DockerSbom =>
        _ =>
            _.Extends(this.Sbom)
                // a target that extends a stage runs after that stage's own target, nothing more: the image has to be built before it is saved
                .After(this.DockerBuildAppImages)
                .After(this.DockerLogin)
                .OnlyWhenSbomsAreMade(this)
                .OnlyWhenAnyDockerImages()
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.GenerateSboms();
                });

    // The images are scanned once they are built and before any is pushed. A scanner is a plugin of its own: a build with none has no scan, and CI always scans
    // with the scanners a build has, where a local build only does with --localDockerScan.
    public Target DockerScan =>
        _ =>
            _.Extends(this.Sbom)
                .After(this.DockerBuildAppImages)
                .Before(this.DockerPublishImages)
                .OnlyWhenChangedDockerImages()
                .OnlyWhenImagesAreScanned(this)
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<IDockerService>(s =>
                {
                    this.RequireDockerInCi();
                    s.ScanImages();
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
        // the scanners are plugins of their own, which add themselves to this
        container.Collection.Register<IDockerScanner>(Type.EmptyTypes);
        container.Register<IDockerService, DockerService>();
        container.Collection.Append<IBuildComponent, DockerComponent>();

        Log.Debug("Docker Component added");
    }
}
