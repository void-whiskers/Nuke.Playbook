using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.TestContainers;

namespace Nuke.Playbook.Sql.Internal;

internal sealed class VerifiedDatabase : IVerifiedDatabase
{
    private readonly IDatabaseEngine _engine;
    private readonly GrateDatabaseInstance _instance;

    public VerifiedDatabase(GrateDatabaseInstance instance, IDatabaseEngine engine)
    {
        this._instance = instance;
        this._engine = engine;
    }

    public string ConnectionString => this._instance.Instance.GetConnection().ConnectionString;

    public string EfProviderPackageName => this._engine.EfProviderPackageName;

    public Task<IReadOnlyCollection<string>> GetSchemasAsync() => this._engine.GetSchemasAsync(this._instance.Instance);
}
