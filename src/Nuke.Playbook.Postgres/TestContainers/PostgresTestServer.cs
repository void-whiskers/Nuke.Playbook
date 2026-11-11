using System.Data.Common;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Testcontainers.PostgreSql;

namespace Nuke.Playbook.Postgres.TestContainers;

internal sealed class PostgresTestServer : ISqlTestServer
{
    private const string AdminDatabase = "postgres";

    internal PostgresTestServer(INetwork network, string user, string password, IImage image)
    {
        this.Network = network;
        this.NetworkAlias = "build";

        var postgresBuilder = new PostgreSqlBuilder(image)
            .WithUsername(user)
            .WithPassword(password)
            .WithDatabase(AdminDatabase)
            .WithNetwork(network)
            .WithNetworkAliases(this.NetworkAlias)
            .WithLogger(NullLogger.Instance);

        this.Container = postgresBuilder.Build();

        this.AdminConnectionString = new NpgsqlConnectionStringBuilder
        {
            Host = this.NetworkAlias,
            Port = PostgreSqlBuilder.PostgreSqlPort,
            Database = AdminDatabase,
            Username = user,
            Password = password,
            // https://github.com/npgsql/Npgsql/issues/6360
            // GSS fails unless you have Kerberos installed.
            GssEncryptionMode = GssEncryptionMode.Disable
        }.ConnectionString;
    }

    public IContainer Container { get; }
    public string NetworkAlias { get; }
    public INetwork Network { get; }
    public Dialect Dialect => Dialect.Postgres;

    public string AdminConnectionString { get; }

    public string GetHostAdminConnectionString()
    {
        if (this.Container.State != TestcontainersStates.Running)
        {
            throw new InvalidOperationException($"The postgres test server container '{this.Container.Name}' is not running.");
        }

        // update connection string to point at mapped public port on localhost
        return new NpgsqlConnectionStringBuilder(this.AdminConnectionString)
        {
            Host = this.Container.Hostname,
            Port = this.Container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort),
        }.ConnectionString;
    }

    public string CreateDatabaseConnectionString(string databaseName) =>
        new NpgsqlConnectionStringBuilder(this.AdminConnectionString) { Database = databaseName }.ConnectionString;

    public DbConnection CreateHostConnection(string databaseName)
    {
        var connStringBuilder = new NpgsqlConnectionStringBuilder(this.GetHostAdminConnectionString())
        {
            Database = databaseName,
        };
        return new NpgsqlConnection(connStringBuilder.ConnectionString);
    }
}
