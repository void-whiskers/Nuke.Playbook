using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Postgres.Engine;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.Postgres;

public interface IPostgres : ISql, IPlaybookPlugin<IPostgres>
{
    [Parameter("Docker image to use for the Postgres test container. [env:NUKE_SQL_POSTGRESIMAGE]")]
    public string SqlPostgresImage => this.TryGetValue<string?>(() => this.SqlPostgresImage) ?? PostgresEngine.DefaultImage;

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<IPostgres>.Register(Container container, IPluginContext pluginContext)
    {
        container.Collection.AppendInstance<IDatabaseEngine>(new PostgresEngine(this.SqlPostgresImage, pluginContext.TempDir, pluginContext.FileSystem));
        Log.Debug("Postgres engine registered");
    }
}
