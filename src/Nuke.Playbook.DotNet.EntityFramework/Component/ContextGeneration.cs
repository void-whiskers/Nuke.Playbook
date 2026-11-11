using Nuke.Common.IO;
using Nuke.Playbook.Component.Actions;

namespace Nuke.Playbook.DotNet.EntityFramework.Component;

public class ContextGeneration : BuildAction
{
    public required AbsolutePath ProjectFile { get; init; }
    public required string DatabaseName { get; init; }
    public required string ContextPath { get; init; }
    public required string? ModelsPath { get; init; }
    public required string? ModelsNamespace { get; init; }
    public required string ContextName { get; init; }
    public required IReadOnlyCollection<string> Schemas { get; init; }

    public required string Framework { get; init; }

    public required string? ContextNamespace { get; init; }

    public required bool NoPlural { get; init; }
    public override string Type => nameof(ContextGeneration);
}
