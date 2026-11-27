using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Nuget.Cli.Internal;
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

    [Parameter("[Local only] Push NuGet packages on local builds? (default: false)")]
    public bool LocalNugetPush => this.TryGetValue<bool?>(() => this.LocalNugetPush) ?? false;

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<INuget>.Register(Container container, IPluginContext pluginContext)
    {
        // stateless CLI wrapper, no plugin-specific config - registered unconditionally so
        // DotNetService/PaketService can take it as a real constructor dependency instead of resolving it lazily.
        container.Register<INugetPushCli, NugetPushCli>();
        // the feed and token the build was given, whether or not they are there: promotion checks, and says so if not
        container.RegisterInstance(new NugetFeedSettings(this.NugetFeed, this.NugetToken));
        container.Register<IPackageDownloader<NugetV3Feed>, NugetV3PackageDownloader>();
        container.Register(typeof(INugetService<>), typeof(NugetService<>));
    }
}
