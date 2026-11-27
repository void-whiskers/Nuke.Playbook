using Nuke.Common.IO;

namespace Nuke.Playbook.DotNet.EntityFramework.Cli;

/// <summary>Everything a scaffold run is told, worked out by the caller.</summary>
internal sealed record ScaffoldRequest
{
    public required string Connection { get; init; }
    public required string Provider { get; init; }
    public required string? Configuration { get; init; }
    public required bool NoPluralize { get; init; }
    public required string ContextName { get; init; }
    public required IReadOnlyCollection<string> Schemas { get; init; }
    public required string ContextNamespace { get; init; }
    public required AbsolutePath ModelsPath { get; init; }
    public required AbsolutePath ContextPath { get; init; }
    public required AbsolutePath Project { get; init; }

    /// <summary>The namespace of the models, when it is not the context's.</summary>
    public required string? ModelsNamespace { get; init; }
}
