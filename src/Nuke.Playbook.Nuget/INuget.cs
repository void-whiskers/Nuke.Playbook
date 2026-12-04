using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Nuget.Cli.Internal;
using Nuke.Playbook.Nuget.Sbom;
using Nuke.Playbook.Sbom;
using SimpleInjector;

namespace Nuke.Playbook.Nuget;

public interface INuget : IPackage, IPlaybookPlugin<INuget>
{
    [Parameter("Override Configuration to build, default: CI = Release, Local = Debug [env:NUKE_CONFIGURATION]",
        Name = "Configuration")]
    public string Configuration => this.TryGetValue<string?>(() => this.Configuration) ?? (NukeBuild.IsLocalBuild ? "Debug" : "Release");

    [Parameter("Nuget Feed Url. Required in CI or with --localNugetPush [env:NUKE_NUGETFEED]")]
    public string? NugetFeed => this.TryGetValue(() => this.NugetFeed);

    [Secret, Parameter("Nuget Feed TOKEN. Required in CI or with --localNugetPush [env:NUKE_NUGETTOKEN]")]
    public string? NugetToken => this.TryGetValue(() => this.NugetToken);

    [Parameter("Feed url the software bills of materials package is pushed to. Only required in CI or with --localNugetPush, when software bills of materials are on and there is no Octopus plugin to put them in [env:NUKE_SBOMFEED]")]
    public string? SbomFeed => this.TryGetValue(() => this.SbomFeed);

    [Secret, Parameter("Token for the feed the software bills of materials package is pushed to. Required with the Sbom Feed [env:NUKE_SBOMTOKEN]")]
    public string? SbomToken => this.TryGetValue(() => this.SbomToken);

    [Parameter("[Local only] Push NuGet packages on local builds? (default: false)")]
    public bool LocalNugetPush => this.TryGetValue<bool?>(() => this.LocalNugetPush) ?? false;

    // The package of every software bill of materials this release candidate made. With Octopus (an ISbomDestination) it is a deployment package and goes there,
    // so this is only for a build without it. A local build packs it (to see it) and pushes it only with --localNugetPush, like any package.
    public Target NugetSbomPublish =>
        _ =>
            _.Extends(this.Publish)
                // the package holds every bill of materials the Sbom stage makes
                .After(this.Sbom)
                .OnlyWhenSbomsAreMade(this)
                .OnlyWhenNoSbomDestination(this)
                .ExecutesFromDi<ISbomPackageService>(s => s.PackAndPush(this.SbomFeed, this.SbomToken, push: this.IsServerBuild || this.LocalNugetPush));

    // The release's: the candidate's package at the release version, with the versions inside it changed to match.
    public Target NugetSbomPromote =>
        _ =>
            _.Extends(this.Promotion)
                .OnlyWhenSbomsAreAttached()
                .OnlyWhenNoSbomDestination(this)
                .ExecutesFromDi<ISbomPackageService>(s => s.PromoteAsync(this.SbomFeed, this.SbomToken));

    // the feed is only asked for when the bills are on, the package would be pushed, and no plugin takes the package in its place
    private void RequireTheSbomFeed(IPluginContext pluginContext)
    {
        if (!pluginContext.IncludeSbom || this is ISbomDestination || !(this.IsServerBuild || this.LocalNugetPush))
        {
            return;
        }

        _ = this.SbomFeed ?? throw new InvalidOperationException("Sbom Feed is required when software bills of materials are on, in CI or with --localNugetPush, and there is no Octopus plugin to put them in [env:NUKE_SBOMFEED]");
        _ = this.SbomToken ?? throw new InvalidOperationException("Sbom Token is required with the Sbom Feed [env:NUKE_SBOMTOKEN]");
    }

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<INuget>.Register(Container container, IPluginContext pluginContext)
    {
        this.RequireTheSbomFeed(pluginContext);

        // stateless CLI wrapper, no plugin-specific config - registered unconditionally so
        // DotNetService/PaketService can take it as a real constructor dependency instead of resolving it lazily.
        container.Register<INugetPushCli, NugetPushCli>();
        // the feed and token the build was given, whether or not they are there: promotion checks, and says so if not
        container.RegisterInstance(new NugetFeedSettings(this.NugetFeed, this.NugetToken));
        container.Register<IPackageDownloader<NugetV3Feed>, NugetV3PackageDownloader>();
        container.RegisterInstance<IPackageDownloader<SbomFeed>>(new SbomFeedPackageDownloader(new NugetFeedSettings(this.SbomFeed, this.SbomToken)));
        container.Register(typeof(INugetService<>), typeof(NugetService<>));
        container.Register<ISbomPackageService, SbomPackageService>();
    }
}
