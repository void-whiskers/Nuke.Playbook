using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet.EntityFramework.Cli;
using Nuke.Playbook.DotNet.EntityFramework.Cli.Internal;
using Nuke.Playbook.DotNet.EntityFramework.Internal;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Sql;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.DotNet.EntityFramework;

public interface IEntityFramework : IDotNet, ISql, IPlaybookPlugin<IEntityFramework>
{
    Target EntityFrameworkScaffold => _ => _
        .Extends(this.Compile)
        .After(this.SqlDeploymentVerification)
        .After(this.DotNetRestore)
        .Before(this.DotNetCompile)
        .OnlyWhenEfContextsToGenerate()
        .OnlyWhenDockerCanRun(this)
        .ExecutesFromDi<IEntityFrameworkService>(s => s.ScaffoldAsync());

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<IEntityFramework>.Register(Container container, IPluginContext pluginContext)
    {
        container.Register<IEntityFrameworkCli, EntityFrameworkCli>();
        container.Register<IEntityFrameworkService, EntityFrameworkService>();
        container.Collection.Append<IBuildComponent, EntityFrameworkComponent>();
        Log.Debug("EntityFramework Component added");
    }
}
