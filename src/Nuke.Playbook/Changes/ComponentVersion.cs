namespace Nuke.Playbook.Changes;

public record ComponentVersion
{
    public required string Name { get; init; }
    public required string BaseVersion { get; init; }
    public string? UpdatedVersion { get; init; }
    public bool HasChanged => !string.IsNullOrWhiteSpace(this.UpdatedVersion);

    /// <summary>The version this build produced - the updated version if it changed, otherwise the baseline.</summary>
    public string Version => this.HasChanged ? this.UpdatedVersion! : this.BaseVersion;

    /// <summary>Artifacts this component produces (docker images, packages, ...). Empty for components like Assemblies.</summary>
    public IReadOnlyList<ComponentArtifact> Artifacts { get; init; } = [];
}
