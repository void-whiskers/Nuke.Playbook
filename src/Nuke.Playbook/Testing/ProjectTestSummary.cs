namespace Nuke.Playbook.Testing;

public record ProjectTestSummary
{
    public required string ProjectName { get; init; }
    public int Total { get; init; }
    public int Failed { get; init; }
    public int Skipped { get; init; }
    public TimeSpan Duration { get; init; }

    /// <summary>"{classname}.{name}" for each failed/errored test case.</summary>
    public IReadOnlyCollection<string> FailedTests { get; init; } = [];
}
