using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Octopus.Cli;
using Nuke.Playbook.Octopus.Cli.Internal;
using Nuke.Playbook.Octopus.Internal;
using Nuke.Playbook.Paket;
using Nuke.Playbook.Sbom;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.Octopus;

public interface IOctopusDeployment : IDeploy, IPaket, ISbomDestination, IPlaybookPlugin<IOctopusDeployment>
{
    [Parameter("Octopus service account token. Only required in CI or with --localOctopus. [env:NUKE_OCTOPUSTOKEN]"), Secret]
    internal string? OctopusToken => this.TryGetValue(() => this.OctopusToken);

    [Parameter("Octopus server url. Only required in CI or with --localOctopus. [env:NUKE_OCTOPUSURL]")]
    internal string? OctopusUrl => this.TryGetValue(() => this.OctopusUrl);

    [Parameter("[Local Only] Enable octopus locally.")]
    internal bool LocalOctopus => this.TryGetValue<bool?>(() => this.LocalOctopus) ?? false;

    public Target OctopusDeploymentPackagesPush =>
        _ =>
            _.Extends(this.Deploy)
                .Before(this.OctopusCreateDeployments)
                .OnlyWhenChangedDeploymentPackages()
                .OnlyWhenNotARelease()
                .OnlyWhenOctopusCanRun(this)
                .ExecutesFromDi<IOctopusService>(s => s.PushDeploymentPackagesAsync());

    public Target OctopusCreateDeployments =>
        _ =>
            _.Extends(this.Deploy)
                // only with deployments for something that has changed.
                .OnlyWhenOctopusReleasesToCreate()
                .OnlyWhenOctopusCanRun(this)
                .ExecutesFromDi<IOctopusService>(s =>
                {
                    var environment = Container.GetInstance<IBuildEnvironment>();
                    var link = environment.Ci is GitHubCiHost github ? github.RunLink : string.Empty;

                    return s.CreateDeploymentsAsync(link, environment.Repository);
                });

    public Target OctopusPromote =>
        _ =>
            _.Extends(this.Promotion)
                .After(this.Setup)
                .After(this.CoreBoot)
                .Before(this.OctopusCreateDeployments)
                .OnlyWhenChangedDeploymentPackages()
                .ExecutesFromDi<IOctopusService>(s =>
                {
                    var environment = Container.GetInstance<IBuildEnvironment>();
                    var link = environment.Ci is GitHubCiHost github ? github.RunLink : string.Empty;

                    return s.PromoteAsync(link, environment.Repository);
                });

    // The software bills of materials are a deployment package: a release candidate pushes theirs to every space the repository releases to, before the releases
    // are created so that a project whose process lists it is given a version.
    public Target OctopusSbomPush =>
        _ =>
            _.Extends(this.Deploy)
                .After(this.Sbom)
                .Before(this.OctopusCreateDeployments)
                .OnlyWhenSbomsAreMade(this)
                .OnlyWhenOctopusCanRun(this)
                .ExecutesFromDi<IOctopusService>(s =>
                {
                    var environment = Container.GetInstance<IBuildEnvironment>();
                    var link = environment.Ci is GitHubCiHost github ? github.RunLink : string.Empty;

                    return s.PushSbomPackageAsync(link, environment.Repository);
                });

    public Target OctopusSbomPromote =>
        _ =>
            _.Extends(this.Promotion)
                .After(this.Setup)
                .After(this.CoreBoot)
                .Before(this.OctopusCreateDeployments)
                .OnlyWhenSbomsAreAttached()
                .OnlyWhenOctopusCanRun(this)
                .ExecutesFromDi<IOctopusService>(s =>
                {
                    var environment = Container.GetInstance<IBuildEnvironment>();
                    var link = environment.Ci is GitHubCiHost github ? github.RunLink : string.Empty;

                    return s.PromoteSbomPackageAsync(link, environment.Repository);
                });

    public Target OctopusRefreshDeployments =>
        _ =>
            _.Extends(this.TearDown)
                .Before(this.CoreWorkflowTasks)
                .OnlyWhenAVersioningPullRequest()
                .ExecutesFromDi<IOctopusService>(s => s.RefreshDeploymentsAsync());

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<IOctopusDeployment>.Register(Container container, IPluginContext pluginContext)
    {
        OctopusSettings? settings = null;
        if (this.IsServerBuild || this.LocalOctopus)
        {
            settings = new OctopusSettings
            {
                OctopusToken = this.OctopusToken ??
                               throw new InvalidOperationException("Octopus Token is required when running in CI or with --localOctopus"),
                OctopusUrl = this.OctopusUrl ??
                             throw new InvalidOperationException("Octopus Url is required when running in CI or with --localOctopus"),
            };
            container.RegisterInstance(settings);
        }

        // always registered, unlike OctopusSettings above - IOctopusApiClientFactory needs
        // this resolvable even on a build that never touches Octopus.
        container.RegisterInstance<IOctopusSettingsProvider>(new OctopusSettingsProvider(settings));
        container.Register<IOctopusApiClientFactory, OctopusApiClientFactory>();
        // one instance for the build: it remembers what the server told it, so what validation fetched is there when releases are created
        container.RegisterSingleton<OctopusClient>();
        container.Register<IOctopusClient>(() => container.GetInstance<OctopusClient>());
        container.Register<IPackageDownloader<OctopusFeed>>(() => container.GetInstance<OctopusClient>());
        container.Register<IOctopusService, OctopusService>();
        // only looks anything up on the server when Octopus is in use, as the settings above are only there then
        var octopusInUse = settings != null;
        container.Collection.Append<IBuildComponent>(
            () => new OctopusComponent(octopusInUse ? container.GetInstance<IOctopusService>() : null),
            Lifestyle.Singleton);

        Log.Debug("Octopus Component added");
    }
}
