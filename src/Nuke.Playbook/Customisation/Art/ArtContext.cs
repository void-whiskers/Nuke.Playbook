namespace Nuke.Playbook.Customisation.Art;

/// <summary>Everything an <see cref="IArtGallery"/> has to go on when it chooses the art for a build.</summary>
public sealed record ArtContext
{
    /// <summary>The kind of build.</summary>
    public required ArtChoice Choice { get; init; }

    /// <summary>Whether the build is still succeeding; one that is not gets the failure art.</summary>
    public required bool Succeeding { get; init; }

    public required DateTimeOffset Now { get; init; }

    /// <summary>Whether the build is running on a developer's machine rather than a build server.</summary>
    public required bool IsLocalBuild { get; init; }

    /// <summary>The number of the build on the build server, or 0 when it has none.</summary>
    public required int BuildNumber { get; init; }

    /// <summary>A roll between 0 (inclusive) and 1 (exclusive), drawn once for the build, for the gallery to decide chance events with.</summary>
    public required double Luck { get; init; }
}
