using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.Engine.Internal;
using Nuke.Playbook.Sql.Internal;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.Sql;

public interface ISql : ILint, ICompile, IDocker, IPlaybookPlugin<ISql>
{
    [Parameter("[Local only] Skip Sql Deployment verification on local builds? (default: false)")]
    public bool NoVerify => this.TryGetValue<bool?>(() => this.NoVerify) ?? false;

    public Target SqlDeploymentVerification =>
        _ =>
            _.Extends(this.Compile)
                .After(this.DockerBuildBaseImages)
                .OnlyWhenSqlDatabasesToTest()
                .OnlyWhenVerificationEnabled(this)
                .OnlyWhenDockerCanRun(this)
                .ExecutesFromDi<ISqlService>(s => s.RunDeploymentVerificationAsync());

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<ISql>.Register(Container container, IPluginContext pluginContext)
    {
        // registered here (not by each dialect package) because SimpleInjector throws
        // resolving a collection that was never registered - a build that never composes
        // in ISqlServer/IPostgres still needs ISqlEngineRegistry to resolve to "no engines"
        container.Collection.Register<IDatabaseEngine>(Type.EmptyTypes);
        container.Register<ISqlEngineRegistry, SqlEngineRegistry>();
        container.Register<ISqlService, SqlService>();
        container.Collection.Append<IBuildComponent, SqlComponent>();
        Log.Debug("Sql Component added");
    }
}
