namespace Nuke.Playbook.Deployment;

public record OctopusReleaseArtifact
{
    public required string Name { get; init; }
    public required string Version { get; init; }
    public required string ReferenceName { get; init; }

    /// <summary>Same per-type emoji shown in the Components table (📦 NuGet, 🐳 Docker, etc.) for the build artifact this package was created from.</summary>
    public required string Emoji { get; init; }
}
