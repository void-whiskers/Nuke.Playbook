using System.Data.Common;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;

namespace Nuke.Playbook.Sql.Engine;

// a running, dialect-specific test server (one live instance per dialect per build, see SqlService.EnsureServerAsync)
public interface ISqlTestServer
{
    IContainer Container { get; }
    string NetworkAlias { get; }
    INetwork Network { get; }

    // matches the owning IDatabaseEngine.Dialect - used to look the engine back up (e.g. for verification scripts)
    Dialect Dialect { get; }

    // admin/master connection string, reachable from inside the build's docker network
    string AdminConnectionString { get; }

    // admin/master connection string, reachable from the host (mapped public port)
    string GetHostAdminConnectionString();

    // connection string for a specific logical database, reachable from inside the build's docker network
    string CreateDatabaseConnectionString(string databaseName);

    // opens a host-reachable connection (dialect-specific DbConnection subtype) to a specific logical database
    DbConnection CreateHostConnection(string databaseName);
}
