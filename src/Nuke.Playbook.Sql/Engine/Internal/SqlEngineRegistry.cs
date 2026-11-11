using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Sql.Engine.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class SqlEngineRegistry : ISqlEngineRegistry
{
    private readonly IReadOnlyDictionary<Dialect, IDatabaseEngine> _enginesByDialect;

    public SqlEngineRegistry(IEnumerable<IDatabaseEngine> engines)
    {
        this._enginesByDialect = engines.ToDictionary(e => e.Dialect);
    }

    public bool HasEngine(Dialect dialect) => this._enginesByDialect.ContainsKey(dialect);

    public IDatabaseEngine GetEngine(Dialect dialect) =>
        this._enginesByDialect.TryGetValue(dialect, out var engine)
            ? engine
            : throw new InvalidOperationException(
                $"No database engine is registered for dialect '{dialect}'. Ensure the Nuke.Playbook package that provides it (e.g. ISqlServer) is composed into the build.");
}
