namespace Nuke.Playbook;

/// <summary>The targets a build can be started from.</summary>
public enum PlaybookTarget
{
    /// <summary>The normal CI build: version, build, test, package, publish.</summary>
    FullBuild,

    /// <summary>Takes a pre-built release candidate and converts it into production packages.</summary>
    Promote,

    /// <summary>Cuts the next major release branch.</summary>
    ReleaseMajor,

    /// <summary>Cuts a hotfix branch for the current released version.</summary>
    ReleaseHotFix,
}
