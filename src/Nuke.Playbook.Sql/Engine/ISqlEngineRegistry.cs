namespace Nuke.Playbook.Sql.Engine;

/// <summary>
/// Replaces the static SqlContext.Engines dictionary + RegisterEngine/HasEngine/GetEngine. Each
/// dialect package (ISqlServer, IPostgres, ...) appends its own IDatabaseEngine into the DI
/// container's collection from its own Register (container.Collection.Append&lt;IDatabaseEngine, X&gt;())
/// instead of calling SqlContext.RegisterEngine.
/// </summary>
public interface ISqlEngineRegistry
{
    bool HasEngine(Dialect dialect);
    IDatabaseEngine GetEngine(Dialect dialect);
}
