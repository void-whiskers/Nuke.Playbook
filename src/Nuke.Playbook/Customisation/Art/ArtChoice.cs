namespace Nuke.Playbook.Customisation.Art;

/// <summary>The kinds of build an <see cref="IArtGallery"/> can be asked for art for. Whether the build failed is asked alongside, not a choice of its own.</summary>
public enum ArtChoice
{
    /// <summary>The everyday banner: branch, pull request and release candidate builds.</summary>
    Standard,

    /// <summary>A minor or major release.</summary>
    Release,

    /// <summary>The workflow that cuts a major branch.</summary>
    MajorBump,

    /// <summary>The workflow that cuts a hotfix branch.</summary>
    HotfixBump,

    /// <summary>A hotfix release.</summary>
    Hotfix,

    /// <summary>The pull request that releases: where the release notes are produced.</summary>
    ReleaseNotes,
}
