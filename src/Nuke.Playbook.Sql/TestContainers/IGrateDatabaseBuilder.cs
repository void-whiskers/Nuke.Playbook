namespace Nuke.Playbook.Sql.TestContainers;

internal interface IGrateDatabaseBuilder
{
    IGrateDatabaseBuilder WithProductionImage(string imageName);
    IGrateDatabaseBuilder WithVerifiedSchema(string schema);
    IGrateDatabaseBuilder WithIgnoredObject(string objectName);
    IGrateDatabaseBuilder WithVerifiedSchemaExcludingObjects(string schema, params string[]? ignoredObjects);
    Database Build();
}
