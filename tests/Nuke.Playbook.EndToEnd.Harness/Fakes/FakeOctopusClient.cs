using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Nuke.Playbook.Octopus.Cli;
using Nuke.Playbook.TestHelpers.Fakes;
using Octopus.Client.Model;
using Octopus.Client.Model.BuildInformation;

namespace Nuke.Playbook.EndToEnd.Harness.Fakes;

/// <summary>
/// An Octopus server in memory: answers from the projects, templates, lifecycles and deployments a test sets up, and records
/// what it was asked to do (build information pushed, releases and deployments created).
/// </summary>
internal sealed class FakeOctopusClient : IOctopusClient
{
    private readonly Dictionary<string, EnvironmentResource> _environments = [];
    private readonly Dictionary<string, ProjectResource> _projects = [];
    private readonly Dictionary<string, List<ReleaseTemplatePackage>> _templates = [];
    private int _projectsCreated;
    private int _deploymentCount;
    private int _releaseCount;

    public List<string> AutomaticEnvironmentIds { get; } = [];

    /// <summary>Releases that already exist, as <c>project name/version</c>.</summary>
    public HashSet<string> ExistingReleases { get; } = [];

    /// <summary>The state the deployment tasks Octopus reports are in.</summary>
    public TaskState DeploymentTaskState { get; set; } = TaskState.Success;

    /// <summary>When false, an automatic deployment never appears (as when Octopus has not created it yet).</summary>
    public bool AutomaticDeploymentsAppear { get; set; } = true;

    /// <summary>When set, creating a release throws this.</summary>
    public Exception? CreateReleaseFailure { get; set; }

    public List<(string PackageId, string Version, OctopusBuildInformation Information)> BuildInformation { get; } = [];
    public List<(string Space, ReleaseResource Release)> CreatedReleases { get; } = [];
    public List<(string Space, DeploymentResource Deployment)> CreatedDeployments { get; } = [];
    public List<DeploymentResource> Deployments { get; } = [];

    /// <summary>How many times the deployments were looked for.</summary>
    public int DeploymentSearches { get; private set; }

    /// <summary>Spaces that do not exist on the server; every other space does.</summary>
    public HashSet<string> MissingSpaces { get; } = new(StringComparer.Ordinal);

    /// <summary>Channels (by name) that no project has; every other channel exists.</summary>
    public HashSet<string> MissingChannels { get; } = new(StringComparer.Ordinal);

    public Task<string> ResolveSpaceIdAsync(string space) => Task.FromResult($"Spaces-{space}");

    public Task<string?> FindSpaceIdAsync(string space) =>
        Task.FromResult<string?>(this.MissingSpaces.Contains(space) ? null : $"Spaces-{space}");

    public Task PushBuildInformationAsync(string packageId, string version, OctopusBuildInformation buildInformation)
    {
        this.BuildInformation.Add((packageId, version, buildInformation));
        FakeLog.Did("octopus", $"push build information {packageId} {version}");
        return Task.CompletedTask;
    }

    public Task<ProjectResource?> FindProjectAsync(string space, string projectName) =>
        Task.FromResult(this._projects.GetValueOrDefault($"{space}/{projectName}"));

    public Task<ChannelResource?> FindChannelAsync(string space, ProjectResource project, string channelName) =>
        Task.FromResult<ChannelResource?>(this.MissingChannels.Contains(channelName) ? null : new ChannelResource { Id = $"Channels-{channelName}", Name = channelName, SpaceId = $"Spaces-{space}", LifecycleId = "Lifecycles-1" });

    public Task<DeploymentProcessResource> GetDeploymentProcessAsync(string space, string deploymentProcessId) =>
        Task.FromResult(new DeploymentProcessResource { Id = deploymentProcessId });

    public Task<ReleaseTemplateResource> GetDeploymentTemplateAsync(string space, DeploymentProcessResource process, ChannelResource channel)
    {
        var template = new ReleaseTemplateResource { Packages = [.. this._templates[this._projects.Values.Single(p => string.Equals(p.DeploymentProcessId, process.Id, StringComparison.Ordinal)).Id]] };
        return Task.FromResult(template);
    }

    public Task<ReleaseResource?> FindReleaseByVersionAsync(string space, ProjectResource project, string version) =>
        Task.FromResult(this.ExistingReleases.Contains($"{project.Name}/{version}")
            ? new ReleaseResource { Id = $"Releases-existing-{project.Name}", Version = version, ProjectId = project.Id }
            : this.CreatedReleases.Select(r => r.Release).FirstOrDefault(r => string.Equals(r.ProjectId, project.Id, StringComparison.Ordinal) && string.Equals(r.Version, version, StringComparison.Ordinal)));

    public Task<ReleaseResource> CreateReleaseAsync(string space, ReleaseResource release)
    {
        if (this.CreateReleaseFailure != null)
        {
            throw this.CreateReleaseFailure;
        }

        release.Id = $"Releases-{++this._releaseCount}";
        this.CreatedReleases.Add((space, release));
        FakeLog.Did("octopus", $"create release {release.Version} in {space}");
        return Task.FromResult(release);
    }

    public Task<LifecycleResource> GetLifecycleAsync(string space, string lifecycleId)
    {
        var lifecycle = new LifecycleResource { Id = lifecycleId };
        if (this.AutomaticEnvironmentIds.Count > 0)
        {
            var phase = new PhaseResource { Name = "First" };
            foreach (var id in this.AutomaticEnvironmentIds)
            {
                phase.AutomaticDeploymentTargets.Add(id);
            }

            lifecycle.Phases.Add(phase);
        }

        return Task.FromResult(lifecycle);
    }

    public Task<EnvironmentResource> ResolveEnvironmentAsync(string space, string environmentId) =>
        Task.FromResult(this._environments[environmentId]);

    public Task<EnvironmentResource?> FindEnvironmentByNameAsync(string space, string name) =>
        Task.FromResult(this._environments.Values.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)));

    public Task<DeploymentResource> CreateDeploymentAsync(string space, DeploymentResource deployment)
    {
        deployment.Id = $"Deployments-{++this._deploymentCount}";
        this.CreatedDeployments.Add((space, deployment));
        this.Deployments.Add(deployment);
        FakeLog.Did("octopus", $"create deployment {deployment.Id} in {space}");
        return Task.FromResult(deployment);
    }

    public Task<IReadOnlyCollection<DeploymentResource>> FindDeploymentsAsync(string space, string[] projectIds, string[] environmentIds, int take)
    {
        this.DeploymentSearches++;

        // an automatic deployment exists for every automatic environment of every release created, once Octopus has made it
        var automatic = this.AutomaticDeploymentsAppear
            ? this.CreatedReleases
                .Where(r => projectIds.Contains(r.Release.ProjectId))
                .SelectMany(r => this.AutomaticEnvironmentIds.Select(e => new DeploymentResource { Id = $"Deployments-auto-{r.Release.Id}-{e}", ReleaseId = r.Release.Id, ProjectId = r.Release.ProjectId, EnvironmentId = e }))
            : [];

        var found = this.Deployments.Concat(automatic)
            .Where(d => projectIds.Length == 0 || projectIds.Contains(d.ProjectId))
            .Where(d => environmentIds.Length == 0 || environmentIds.Contains(d.EnvironmentId))
            .Take(take)
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DeploymentResource>>(found);
    }

    public Task<TaskResource> GetDeploymentTaskAsync(string space, DeploymentResource deployment) =>
        Task.FromResult(new TaskResource { Id = $"ServerTasks-{deployment.Id}", State = this.DeploymentTaskState });

    /// <summary>
    /// Projects by <c>space/name</c>; a project that is not added is not found. A package id that is a variable (<c>#{...}</c>) is one
    /// Octopus cannot resolve until deployment, as the server reports it.
    /// </summary>
    [SuppressMessage("Globalization", "CA1308", Justification = "Octopus slugs are lower-case")]
    public FakeOctopusClient WithProject(string space, string name, params (string PackageId, string Action, string Reference)[] packages)
    {
        var project = new ProjectResource { Id = $"Projects-{++this._projectsCreated}", Name = name, Slug = name.ToLowerInvariant(), DeploymentProcessId = $"deploymentprocess-{name}" };
        this._projects[$"{space}/{name}"] = project;
        this._templates[project.Id] = packages.Select(p => new ReleaseTemplatePackage { PackageId = p.PackageId, ActionName = p.Action, PackageReferenceName = p.Reference, IsResolvable = !p.PackageId.Contains("#{", StringComparison.Ordinal) }).ToList();
        return this;
    }

    /// <summary>The environments the channels' lifecycle deploys to as soon as a release exists.</summary>
    public FakeOctopusClient WithAutomaticDeployments(params string[] environmentNames)
    {
        foreach (var name in environmentNames)
        {
            this._environments[$"Environments-{name}"] = new EnvironmentResource { Id = $"Environments-{name}", Name = name };
            this.AutomaticEnvironmentIds.Add($"Environments-{name}");
        }

        return this;
    }

    /// <summary>An environment that exists, for deploying to by name.</summary>
    public FakeOctopusClient WithEnvironment(string name)
    {
        this._environments[$"Environments-{name}"] = new EnvironmentResource { Id = $"Environments-{name}", Name = name };
        return this;
    }
}
