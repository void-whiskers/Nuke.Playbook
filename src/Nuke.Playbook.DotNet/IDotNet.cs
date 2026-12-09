using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet.Cli;
using Nuke.Playbook.DotNet.Cli.Internal;
using Nuke.Playbook.DotNet.Internal;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Paket;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.DotNet;

public interface IDotNet : ILint, ITest, IPaket, IDocker, IPlaybookPlugin<IDotNet>
{
    [PublicAPI]
    public Target DotNetCreateSolutions =>
        _ =>
            _.Extends(this.Setup)
                .After(this.CoreBoot)
                .OnlyWhenPreparingABuildOrRemakingSboms()
                .ExecutesFromDi<IDotNetService>(s => s.CreateSolutions());

    [PublicAPI]
    public Target DotNetFormat =>
        _ =>
            _.Extends(this.Lint)
                // formatting runs with --no-restore: the style rules need the restored projects, which Setup restores once, rather than the
                // formatter restoring every solution itself, twice
                .After(this.DotNetRestore)
                .OnlyWhenDotnetProjectsToBuild()
                .ExecutesFromDi<IDotNetService>(s => s.Format(this.ApplyLintFixes && NukeBuild.IsLocalBuild));

    [PublicAPI]
    public Target DotNetApplyVersioning => _ =>
        _.Extends(this.Setup)
            .After(this.DotNetCreateSolutions)
            .OnlyWhenPreparingABuild()
            .OnlyWhenDotnetProjectsToVersion()
            .ExecutesFromDi<IDotNetService>(s => s.ApplyVersioning());

    [PublicAPI]
    public Target DotNetRestore =>
        _ =>
            _.Extends(this.Setup)
                // after the projects are stamped with their versions, which the restore reads, and before anything formats or compiles them
                .After(this.DotNetCreateSolutions, this.DotNetApplyVersioning)
                .OnlyWhenPreparingABuildOrRemakingSboms()
                .OnlyWhenDotnetProjectsToBuild()
                .ExecutesFromDi<IDotNetService>(s => s.Restore());

    public Target DotNetCompile =>
        _ =>
            _.Extends(this.Compile)
                .After(this.DotNetRestore)
                .OnlyWhenDotnetProjectsToBuild()
                .ExecutesFromDi<IDotNetService>(s => s.Compile());

    [PublicAPI]
    public Target DotNetPublish =>
        _ =>
            _.Extends(this.Compile)
                .After(this.DotNetCompile)
                .OnlyWhenDotnetProjectsToPublish()
                .ExecutesFromDi<IDotNetService>(s => s.Publish());

    [PublicAPI]
    public Target DotNetUnitTest =>
        _ =>
            _.Extends(this.Test)
                .OnlyWhenDotnetUnitTests()
                .ExecutesFromDi<IDotNetService>(s => s.RunUnitTests(this.IsLocalBuild));

    [PublicAPI]
    public Target DotNetIntegrationTest =>
        _ =>
            _.Extends(this.Test)
                .After(this.DotNetUnitTest)
                .OnlyWhenDotnetIntegrationTests()
                .ExecutesFromDi<IDotNetService>(s => s.RunIntegrationTests(this.IsLocalBuild));


    // in the stage between packaging and publishing, where every bill of materials is made, to be collected into the SBOM package: one for every .NET item of the
    // repository, changed or not, so that the release has a bill of the whole of it
    [PublicAPI]
    public Target DotNetSbom =>
        _ =>
            _.Extends(this.Sbom)
                .After(this.DotNetRestore)
                .OnlyWhenSbomsAreMade(this)
                .OnlyWhenDotnetProjectsHaveASbom()
                .ExecutesFromDi<IDotNetService>(s => s.GenerateSbom());

    // a release whose candidate pushed no bills of materials package makes the bills it attaches itself, from the projects it restored, at the release versions
    [PublicAPI]
    public Target DotNetSbomRemake =>
        _ =>
            _.Extends(this.Promotion)
                .After(this.DotNetRestore)
                .OnlyWhenSbomsAreRemade()
                .OnlyWhenDotnetProjectsHaveASbom()
                .ExecutesFromDi<IDotNetService>(s => s.GenerateSbom());
    public Target DotNetNugetPack =>
        _ =>
            _.Extends(this.Package)
                .OnlyWhenDotnetProjectsToPack()
                .ExecutesFromDi<IDotNetService>(s => s.NugetPack());

    [PublicAPI]
    public Target DotNetNugetPush =>
        _ =>
            _.Extends(this.Publish)
                .OnlyWhenDotnetProjectsToPack()
                .OnlyWhenNugetCanPush(this)
                .ExecutesFromDi<IDotNetService>(s => s.NugetPush(this.NugetFeed, this.NugetToken));

    public Target DotNetPromote =>
        _ =>
            _.Extends(this.Promotion)
                .OnlyWhenDotNetPackagesToPromote()
                .ExecutesFromDi<IDotNetService>(s => s.PromoteAsync(this.NugetFeed, this.NugetToken));

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<IDotNet>.Register(Container container, IPluginContext pluginContext)
    {
        container.RegisterInstance(new DotNetSettings
        {
            Configuration = this.Configuration,
            DotnetTempDirectory = pluginContext.TempDir / "dotnet",
            NuGetPackageDirectory = pluginContext.TempDir / "packages" / "nuget" / "dotnet-pack",
            NuGetPromoteDirectory = pluginContext.TempDir / "promotion" / "nuget" / "dotnet-pack",
        });

        var solutionState = new DotNetSolutionState();
        container.RegisterInstance<IDotNetSolutionState>(solutionState);
        container.RegisterInstance<IDotNetSolutionStateMutator>(solutionState);

        container.Register<IDotNetCli, DotNetCli>();
        container.Register<IDotNetService, DotNetService>();
        container.Collection.Append<IBuildComponent, DotnetComponent>();

        Log.Debug("Dotnet Component added");
    }
}
