namespace Nuke.Playbook.Testing;

public record DatabaseVerificationSummary
{
    public required string DatabaseName { get; init; }
    public DatabaseVerificationOutcome Outcome { get; init; }

    /// <summary>Populated for <see cref="DatabaseVerificationOutcome.MigrationFailed"/>. Null otherwise.</summary>
    public string? Message { get; init; }

    public int TotalObjects { get; init; }
    public int Passed { get; init; }
    public int Failed { get; init; }
    public int Skipped { get; init; }

    /// <summary>"[schema].[object]: message" for each failed object.</summary>
    public IReadOnlyCollection<string> FailedObjects { get; init; } = [];

    /// <summary>How long the whole per-database verification run took (base image + local migration + schema verification).</summary>
    public TimeSpan Duration { get; init; }
}
