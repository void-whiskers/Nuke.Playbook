namespace Nuke.Playbook.Testing;

public enum DatabaseVerificationOutcome
{
    Passed,
    MigrationFailed,
    SchemaValidationFailed,
    Error
}
