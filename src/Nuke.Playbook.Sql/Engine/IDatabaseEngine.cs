using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Nuke.Playbook.Sql.TestContainers;

namespace Nuke.Playbook.Sql.Engine;

public interface IDatabaseEngine
{
    // matches the `[sql] dialect=` value in a package's build.toml
    Dialect Dialect { get; }

    string TestImage { get; }

    string EfProviderPackageName { get; }

    IVerificationQueries VerificationQueries { get; }

    Task<ISqlTestServer> CreateTestServerAsync(INetwork network, string image);

    Task<IReadOnlyCollection<string>> GetSchemasAsync(Database database);

    // mounts whatever this dialect needs into the container so migrations install the
    // DatabaseVerification schema/tables/sprocs - same sproc names across every dialect,
    // different (dialect-owned) implementation, see TestContainers.Internal.DatabaseVerification.RunVerificationTestsAsync
    Task<ContainerBuilder> AddVerificationScriptsAsync(ContainerBuilder container);
}
