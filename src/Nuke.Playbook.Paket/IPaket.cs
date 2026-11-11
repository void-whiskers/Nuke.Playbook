using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Paket.Cli;
using Nuke.Playbook.Paket.Cli.Internal;
using Nuke.Playbook.Paket.Internal;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.Paket;

public interface IPaket : INuget, IPlaybookPlugin<IPaket>
{
    public Target PaketPrepareTemplateFiles =>
        _ =>
            _.Extends(this.Package)
                .OnlyWhenPaketFilesToCreate()
                .ExecutesFromDi<IPaketService>(s => s.PrepareTemplateFiles());

    public Target PaketPack =>
        _ =>
            _.Extends(this.Package)
                .After(this.PaketPrepareTemplateFiles)
                .OnlyWhenPaketFilesToPack()
                .ExecutesFromDi<IPaketService>(s => s.Pack());

    [PublicAPI]
    public Target PaketNugetPush =>
        _ =>
            _.Extends(this.Publish)
                .OnlyWhenPaketFilesToPush()
                .OnlyWhenNugetCanPush(this)
                .ExecutesFromDi<IPaketService>(s => s.NugetPush(this.NugetFeed, this.NugetToken));

    public Target PaketPromote =>
        _ =>
            _.Extends(this.Promotion)
                .OnlyWhenPaketPackagesToPromote()
                .ExecutesFromDi<IPaketService>(s => s.PromoteAsync(this.NugetFeed, this.NugetToken));

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<IPaket>.Register(Container container, IPluginContext pluginContext)
    {
        container.RegisterInstance(new PaketSettings
        {
            Configuration = this.Configuration,
            PackageDirectory = pluginContext.TempDir / "packages" / "nuget" / "paket",
            PromotionDirectory = pluginContext.TempDir / "promotion" / "nuget" / "paket",
        });
        container.Register<IPaketCli, PaketCli>();
        container.Register<IPaketService, PaketService>();
        container.Collection.Append<IBuildComponent, PaketComponent>();

        Log.Debug("Paket Component added");
    }
}
