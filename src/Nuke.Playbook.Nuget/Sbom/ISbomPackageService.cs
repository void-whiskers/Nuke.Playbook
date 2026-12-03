namespace Nuke.Playbook.Nuget.Sbom;

/// <summary>
/// Where the software bills of materials package goes when the build has no Octopus plugin: pushed to a feed of its own by a release candidate, and promoted from
/// it with the release.
/// </summary>
internal interface ISbomPackageService
{
    /// <summary>Packs every bill of materials this build made, and pushes the package when <paramref name="push"/> (a local build packs it so it can be looked at, and pushes only when asked).</summary>
    void PackAndPush(string? sbomFeed, string? sbomToken, bool push);

    /// <summary>
    /// Downloads the candidate's package, changes the versions inside it to the release's, pushes it as the release version, and keeps the files in the build's
    /// temp directory for the release to attach.
    /// </summary>
    Task PromoteAsync(string? sbomFeed, string? sbomToken);
}
