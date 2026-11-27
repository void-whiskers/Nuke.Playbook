using Nuke.Common.Git;

namespace Nuke.Playbook.Octopus;

/// <summary>The one service interface for this component library - every IOctopusDeployment target's body calls straight into this.</summary>
internal interface IOctopusService
{
    Task PushDeploymentPackagesAsync();
    Task CreateDeploymentsAsync(string buildInfoLink, GitRepository repository);
    Task PromoteAsync(string buildInfoLink, GitRepository repository);
    Task RefreshDeploymentsAsync();

    /// <summary>
    /// Checks a project a build intends to release against the server: its space, the project, the channel for this kind of build, and
    /// that the deployment process only needs packages <paramref name="producedPackageIds"/> contains. Returns what is wrong, nothing
    /// when all is well. Looks everything up through the (caching) client, so creating the release later finds it already fetched.
    /// </summary>
    Task<IReadOnlyCollection<string>> ValidateReleaseAsync(string space, string projectName, IReadOnlyCollection<string> producedPackageIds);
}
