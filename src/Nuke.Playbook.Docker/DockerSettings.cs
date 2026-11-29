namespace Nuke.Playbook.Docker;

/// <summary>
/// Replaces the mutable static state on DockerContext (registry/org/build-time tags). Only
/// registered when Docker is actually active (IsServerBuild || CanRunDockerLocally) - a build
/// resolving this when it isn't gets a clear "not registered" activation error instead of the old
/// "Docker Setup has not been performed" InvalidOperationException, same intent either way.
/// </summary>
internal sealed record DockerSettings
{
    /// <summary>Full push registry, https:// stripped - e.g. "ghcr.io/org".</summary>
    public required string PushRegistry { get; init; }

    /// <summary>Registry host only - e.g. "ghcr.io".</summary>
    public required string RegistryName { get; init; }

    /// <summary>Registry path only - e.g. "org".</summary>
    public required string RepositoryName { get; init; }

    public required string Org { get; init; }

    public required IReadOnlyCollection<string> BuildTimeTags { get; init; }
}
