using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.Sql.Action;

public class GrateDatabaseVerification : BuildAction
{
    public override string Type => nameof(GrateDatabaseVerification);

    public required Dialect Dialect { get; init; }
    public required string VerificationTagName { get; init; }
    public required IReadOnlyCollection<string> Schemas { get; init; }
    public required IReadOnlyCollection<string> IgnoredObjects { get; init; }

    public required string? LocalBase { get; init; }
}
