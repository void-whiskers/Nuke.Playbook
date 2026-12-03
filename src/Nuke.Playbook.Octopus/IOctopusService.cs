using Nuke.Common.Git;

namespace Nuke.Playbook.Octopus;

/// <summary>The one service interface for this component library - every IOctopusDeployment target's body calls straight into this.</summary>
internal interface IOctopusService
{
    Task PushDeploymentPackagesAsync();
    Task CreateDeploymentsAsync(string buildInfoLink, GitRepository repository);
    Task PromoteAsync(string buildInfoLink, GitRepository repository);

    /// <summary>Packs the software bills of materials of a release candidate and pushes the package to the built-in feed of every space the repository releases to, with its build information.</summary>
    Task PushSbomPackageAsync(string buildInfoLink, GitRepository repository);

    /// <summary>Promotes the candidate's software bills of materials package, in every space, to the release version, with the versions inside it changed to match.</summary>
    Task PromoteSbomPackageAsync(string buildInfoLink, GitRepository repository);
    Task RefreshDeploymentsAsync();

    /// <summary>
    /// Checks a project a build intends to release against the server: its space, the project, the channel for this kind of build, and
    /// that the deployment process only needs packages <paramref name="producedPackageIds"/> contains. Returns what is wrong, nothing
    /// when all is well. Looks everything up through the (caching) client, so creating the release later finds it already fetched.
    /// </summary>
    Task<IReadOnlyCollection<string>> ValidateReleaseAsync(string space, string projectName, IReadOnlyCollection<string> producedPackageIds);
}
