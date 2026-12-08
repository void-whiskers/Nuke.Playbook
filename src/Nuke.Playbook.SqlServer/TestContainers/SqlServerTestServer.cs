using System.Data.Common;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Testcontainers.MsSql;

namespace Nuke.Playbook.SqlServer.TestContainers;

internal sealed class SqlServerTestServer : ISqlTestServer
{
    internal SqlServerTestServer(INetwork network, string user, string password, string image)
    {
        this.Network = network;
        this.NetworkAlias = "build";
        var msSqlBuilder = new MsSqlBuilder(image)
            .WithPassword(password)
            .WithNetwork(network)
            .WithNetworkAliases(this.NetworkAlias)
            .WithLogger(NullLogger.Instance);

        this.Container = msSqlBuilder.Build();
        var connStringBuilder = new SqlConnectionStringBuilder
        {
            DataSource = $"{this.NetworkAlias},1433",
            InitialCatalog = "master",
            UserID = user,
            Password = password,
            TrustServerCertificate = true,
            Encrypt = false,
            IntegratedSecurity = false,
        };

        this.AdminConnectionString = connStringBuilder.ConnectionString;
    }

    public IContainer Container { get; }
    public string NetworkAlias { get; }
    public INetwork Network { get; }
    public Dialect Dialect => Dialect.MsSql;

    public string AdminConnectionString { get; }

    public string GetHostAdminConnectionString()
    {
        if (this.Container.State != TestcontainersStates.Running)
        {
            throw new InvalidOperationException($"The sql server container '{this.Container.Name}' is not running.");
        }

        // update connection string to point at mapped public port on localhost
        return new SqlConnectionStringBuilder(this.AdminConnectionString)
        {
            DataSource = $"{this.Container.Hostname},{this.Container.GetMappedPublicPort(MsSqlBuilder.MsSqlPort)}",
        }.ConnectionString;
    }

    // What grate connects to the database it migrates with. Before it creates a database, grate checks whether it exists by opening a connection to it,
    // and SqlClient treats the answer, error 4060 "cannot open database", as transient: by default it waits 10s and tries once more (ConnectRetryCount),
    // then blocks the connection pool for 5s (PoolBlockingPeriod), which grate's wait for the database it has just created sits out. Together they cost
    // 16s each time a database is first created. ConnectRetryCount=0 also stops SqlClient reconnecting a dropped idle connection, which a server on the
    // build's own Docker network has no reason to drop.
    public string CreateDatabaseConnectionString(string databaseName) =>
        new SqlConnectionStringBuilder(this.AdminConnectionString)
        {
            InitialCatalog = databaseName,
            ConnectRetryCount = 0,
            PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock,
        }.ConnectionString;

    public DbConnection CreateHostConnection(string databaseName)
    {
        var connStringBuilder = new SqlConnectionStringBuilder(this.GetHostAdminConnectionString())
        {
            InitialCatalog = databaseName,
        };
        return new SqlConnection(connStringBuilder.ConnectionString);
    }
}
