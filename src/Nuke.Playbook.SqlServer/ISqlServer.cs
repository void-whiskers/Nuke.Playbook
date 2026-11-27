using System.Diagnostics.CodeAnalysis;
using Nuke.Common;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.SqlServer.Engine;
using Serilog;
using SimpleInjector;

namespace Nuke.Playbook.SqlServer;

public interface ISqlServer : ISql, IPlaybookPlugin<ISqlServer>
{
    [Parameter("Docker image to use for the SQL Server test container. [env:NUKE_SQL_MSSQLIMAGE]")]
    public string SqlMsSqlImage => this.TryGetValue<string?>(() => this.SqlMsSqlImage) ?? SqlServerEngine.DefaultImage;

    [SuppressMessage("Design", "CA1033", Justification = "Register is the plugin registration hook, called only by the boot code through IPlaybookPlugin<T>, so it is deliberately not part of the interface's own surface")]
    void IPlaybookPlugin<ISqlServer>.Register(Container container, IPluginContext pluginContext)
    {
        container.Collection.AppendInstance<IDatabaseEngine>(new SqlServerEngine(this.SqlMsSqlImage, pluginContext.TempDir, pluginContext.FileSystem));
        Log.Debug("SqlServer engine registered");
    }
}
