namespace Nuke.Playbook.DotNet.EntityFramework.Cli;

/// <summary>
/// Thin wrapper over `dotnet ef dbcontext scaffold`. No branching belongs here.
/// Contract-tested against the real `dotnet ef` and a Postgres container.
/// </summary>
internal interface IEntityFrameworkCli
{
    void Scaffold(ScaffoldRequest request);
}
