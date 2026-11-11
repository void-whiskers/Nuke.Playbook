using Octopus.Client.Model;
using Octopus.Client.Model.BuildInformation;

namespace Nuke.Playbook.Octopus.Cli;

/// <summary>
/// The high-level Octopus.Client surface OctopusService needs - uploading build info, finding/
/// creating releases and deployments, resolving projects/channels/environments. Callers never see
/// a Space/IOctopusSpaceAsyncRepository/IOctopusAsyncClient - every method takes a space name and
/// resolves (and caches) whatever Octopus.Client plumbing that needs internally, same reasoning as
/// IGitClient: a thin, un-branching pass-through to an external client, with OctopusService keeping
/// all the actual decision logic (which project to release to, what channel, when to skip, ...).
/// What the server says about a space, project, channel, deployment process, lifecycle or environment
/// does not change during a build, so each is looked up once and remembered; validating the meta files
/// early therefore also warms what creating the releases later needs.
/// </summary>
public interface IOctopusClient
{
    /// <summary>Space id for a space name - e.g. for building a NuGet push source URL.</summary>
    Task<string> ResolveSpaceIdAsync(string space);

    /// <summary>Null when there is no space of that name - never throws for "not found".</summary>
    Task<string?> FindSpaceIdAsync(string space);

    Task PushBuildInformationAsync(string packageId, string version, OctopusBuildInformation buildInformation);

    Task<ProjectResource?> FindProjectAsync(string space, string projectName);

    /// <summary>Null when the project has no channel of that name - never throws for "not found".</summary>
    Task<ChannelResource?> FindChannelAsync(string space, ProjectResource project, string channelName);

    Task<DeploymentProcessResource> GetDeploymentProcessAsync(string space, string deploymentProcessId);
    Task<ReleaseTemplateResource> GetDeploymentTemplateAsync(string space, DeploymentProcessResource process, ChannelResource channel);

    /// <summary>Null when no release exists for that version yet - never throws for "not found".</summary>
    Task<ReleaseResource?> FindReleaseByVersionAsync(string space, ProjectResource project, string version);

    Task<ReleaseResource> CreateReleaseAsync(string space, ReleaseResource release);

    Task<LifecycleResource> GetLifecycleAsync(string space, string lifecycleId);
    Task<EnvironmentResource> ResolveEnvironmentAsync(string space, string environmentId);
    Task<EnvironmentResource?> FindEnvironmentByNameAsync(string space, string name);

    Task<DeploymentResource> CreateDeploymentAsync(string space, DeploymentResource deployment);
    Task<IReadOnlyCollection<DeploymentResource>> FindDeploymentsAsync(string space, string[] projectIds, string[] environmentIds, int take);
    Task<TaskResource> GetDeploymentTaskAsync(string space, DeploymentResource deployment);
}
