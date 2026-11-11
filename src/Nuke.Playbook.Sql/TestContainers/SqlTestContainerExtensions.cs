using System.IO.Abstractions;
using DotNet.Testcontainers.Networks;
using Nuke.Common.IO;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.TestContainers.Internal;

namespace Nuke.Playbook.Sql.TestContainers;

internal static class SqlTestContainerExtensions
{
    public static IDatabaseBuilder Database(this INetwork network, IFileSystem fileSystem, ISqlTestServer server, IDatabaseEngine engine, AbsolutePath verificationResultsDirectory, string databaseName, string imageName)
    {
        return new DatabaseBuilder(server, engine, verificationResultsDirectory, databaseName, network, imageName, fileSystem);
    }
}
