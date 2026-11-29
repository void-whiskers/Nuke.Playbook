using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Sql.Engine;

[SuppressMessage("Performance", "CA1812", Justification = "Dapper Model")]
public class VerificationTestResult
{
    public required string SchemaName { get; init; }
    public required string ObjectName { get; init; }
    public TestResult TestResult { get; init; }
    public string? Message { get; init; }
}
