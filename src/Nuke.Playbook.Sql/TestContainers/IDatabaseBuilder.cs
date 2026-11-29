namespace Nuke.Playbook.Sql.TestContainers;

internal interface IDatabaseBuilder
{
    IGrateDatabaseBuilder WithGrateProject(string dockerFilePath, string version, string? localBase);
}
