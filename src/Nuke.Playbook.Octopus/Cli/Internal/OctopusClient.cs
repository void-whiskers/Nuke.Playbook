using System.Diagnostics.CodeAnalysis;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Octopus.Action;
using Octopus.Client;
using Octopus.Client.Exceptions;
using Octopus.Client.Model;
using Octopus.Client.Model.BuildInformation;

namespace Nuke.Playbook.Octopus.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class OctopusClient : IOctopusClient, IPackageDownloader<OctopusFeed>
{
    private readonly Dictionary<string, ChannelResource> _channelCache = [];
    private readonly IOctopusApiClientFactory _clientFactory;
    private readonly Dictionary<string, EnvironmentResource> _environmentByNameCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EnvironmentResource> _environmentCache = [];
    private readonly Dictionary<string, LifecycleResource> _lifecycleCache = [];
    private readonly Dictionary<string, DeploymentProcessResource> _processCache = [];
    private readonly Dictionary<string, ProjectResource> _projectCache = [];
    private readonly Dictionary<string, SpaceResource> _spaceCache = [];
    private readonly Dictionary<string, IOctopusSpaceAsyncRepository> _spaceRepositoryCache = [];
    private readonly Dictionary<string, ReleaseTemplateResource> _templateCache = [];

    public OctopusClient(IOctopusApiClientFactory clientFactory)
    {
        this._clientFactory = clientFactory;
    }

    public async Task<string> ResolveSpaceIdAsync(string space)
    {
        var resolved = await this.ResolveSpaceAsync(space).ConfigureAwait(false);
        return resolved.Id;
    }

    public async Task<string?> FindSpaceIdAsync(string space)
    {
        if (this._spaceCache.TryGetValue(space, out var cached))
        {
            return cached.Id;
        }

        var client = await this._clientFactory.GetClientAsync().ConfigureAwait(false);
        var found = await client.Repository.ForSystem().Spaces.FindByName(space, CancellationToken.None).ConfigureAwait(false);
        if (found == null)
        {
            return null;
        }

        this._spaceCache[space] = found;
        return found.Id;
    }

    public async Task PushBuildInformationAsync(string packageId, string version, OctopusBuildInformation buildInformation)
    {
        var client = await this._clientFactory.GetClientAsync().ConfigureAwait(false);
        await client.Repository.BuildInformationRepository.Push(packageId, version, buildInformation, OverwriteMode.OverwriteExisting).ConfigureAwait(false);
    }

    public async Task<ProjectResource?> FindProjectAsync(string space, string projectName)
    {
        var key = $"{space}/{projectName}";
        if (this._projectCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var project = await repository.Projects.FindByName(projectName, CancellationToken.None).ConfigureAwait(false);
        if (project != null)
        {
            this._projectCache[key] = project;
        }

        return project;
    }

    public async Task<ChannelResource?> FindChannelAsync(string space, ProjectResource project, string channelName)
    {
        var key = $"{project.Id}/{channelName}";
        if (this._channelCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var channel = await repository.Channels.FindByName(project, channelName).ConfigureAwait(false);
        if (channel != null)
        {
            this._channelCache[key] = channel;
        }

        return channel;
    }

    public async Task<DeploymentProcessResource> GetDeploymentProcessAsync(string space, string deploymentProcessId)
    {
        if (this._processCache.TryGetValue(deploymentProcessId, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var process = await repository.DeploymentProcesses.Get(deploymentProcessId, CancellationToken.None).ConfigureAwait(false);
        this._processCache[deploymentProcessId] = process;
        return process;
    }

    public async Task<ReleaseTemplateResource> GetDeploymentTemplateAsync(string space, DeploymentProcessResource process, ChannelResource channel)
    {
        var key = $"{process.Id}/{channel.Id}";
        if (this._templateCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var template = await repository.DeploymentProcesses.GetTemplate(process, channel, CancellationToken.None).ConfigureAwait(false);
        this._templateCache[key] = template;
        return template;
    }

    public async Task<ReleaseResource?> FindReleaseByVersionAsync(string space, ProjectResource project, string version)
    {
        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);

        try
        {
            return await repository.Projects.GetReleaseByVersion(project, version, CancellationToken.None).ConfigureAwait(false);
        }
        catch (OctopusResourceNotFoundException)
        {
            return null;
        }
    }

    public async Task<ReleaseResource> CreateReleaseAsync(string space, ReleaseResource release)
    {
        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        return await repository.Releases.Create(release, CancellationToken.None).ConfigureAwait(false);
    }

    public async Task<LifecycleResource> GetLifecycleAsync(string space, string lifecycleId)
    {
        if (this._lifecycleCache.TryGetValue(lifecycleId, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var lifecycle = await repository.Lifecycles.Get(lifecycleId, CancellationToken.None).ConfigureAwait(false);
        this._lifecycleCache[lifecycleId] = lifecycle;
        return lifecycle;
    }

    // environments are shared across projects, so resolving each one's name/id is worth memoizing
    // for the run rather than re-fetching per project - moved here verbatim from OctopusService.
    public async Task<EnvironmentResource> ResolveEnvironmentAsync(string space, string environmentId)
    {
        if (this._environmentCache.TryGetValue(environmentId, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var environment = await repository.Environments.Get(environmentId, CancellationToken.None).ConfigureAwait(false);
        this._environmentCache[environmentId] = environment;
        return environment;
    }

    public async Task<EnvironmentResource?> FindEnvironmentByNameAsync(string space, string name)
    {
        var key = $"{space}/{name}";
        if (this._environmentByNameCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var environment = await repository.Environments.FindByName(name, CancellationToken.None).ConfigureAwait(false);
        if (environment != null)
        {
            this._environmentByNameCache[key] = environment;
            this._environmentCache[environment.Id] = environment;
        }

        return environment;
    }

    public async Task<DeploymentResource> CreateDeploymentAsync(string space, DeploymentResource deployment)
    {
        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        return await repository.Deployments.Create(deployment, CancellationToken.None).ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<DeploymentResource>> FindDeploymentsAsync(string space, string[] projectIds, string[] environmentIds, int take)
    {
        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        var page = await repository.Deployments.FindBy(projectIds, environmentIds, take: take).ConfigureAwait(false);
        return page.Items.ToArray();
    }

    public async Task<TaskResource> GetDeploymentTaskAsync(string space, DeploymentResource deployment)
    {
        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);
        return await repository.Deployments.GetTask(deployment).ConfigureAwait(false);
    }

    public async Task<Stream> DownloadAsync(LibraryPromotion promotion)
    {
        var space = (promotion.Artifact as DeploymentPackage)?.Space ?? (promotion.Artifact as SbomDeploymentPackage)?.Space
                    ?? throw new InvalidOperationException($"'{promotion.Artifact.NativeFullName}' is not an Octopus deployment package, so it has no Octopus space to download from.");
        var repository = await this.GetSpaceRepositoryAsync(space).ConfigureAwait(false);

        var packageId = promotion.Artifact.NativeFullName;
        var version = promotion.Versions.VersionAtBuildTime;

        var package = await repository.BuiltInPackageRepository.GetPackage(packageId, version.ToString()).ConfigureAwait(false);
        if (!package.Links.TryGetValue("Raw", out var rawLink))
        {
            throw new InvalidOperationException($"Package '{packageId}' {version} has no raw download link on the built-in feed.");
        }

        return await repository.Client.GetContent(rawLink.AsString(), CancellationToken.None).ConfigureAwait(false);
    }

    // projects/channels/releases/etc. all live in a specific Octopus Space, and Octopus.Client only
    // searches within whatever Space a repository is explicitly scoped to (client.Repository itself
    // has an unspecified scope) - so every operation above needs its Space resolved via the
    // system-scoped Spaces repository first. Both the resolved Space and the space-scoped repository
    // built from it are worth memoizing for the run rather than re-fetching per call.
    private async Task<IOctopusSpaceAsyncRepository> GetSpaceRepositoryAsync(string space)
    {
        if (this._spaceRepositoryCache.TryGetValue(space, out var cached))
        {
            return cached;
        }

        var client = await this._clientFactory.GetClientAsync().ConfigureAwait(false);
        var resolved = this._spaceCache.TryGetValue(space, out var spaceResource)
            ? spaceResource
            : await this.ResolveSpaceViaClientAsync(client, space).ConfigureAwait(false);

        var repository = client.Repository.ForSpace(resolved);
        this._spaceRepositoryCache[space] = repository;
        return repository;
    }

    private async Task<SpaceResource> ResolveSpaceAsync(string space)
    {
        if (this._spaceCache.TryGetValue(space, out var cached))
        {
            return cached;
        }

        var client = await this._clientFactory.GetClientAsync().ConfigureAwait(false);
        return await this.ResolveSpaceViaClientAsync(client, space).ConfigureAwait(false);
    }

    private async Task<SpaceResource> ResolveSpaceViaClientAsync(IOctopusAsyncClient client, string space)
    {
        if (this._spaceCache.TryGetValue(space, out var cached))
        {
            return cached;
        }

        var resolved = await client.Repository.ForSystem().Spaces.FindByName(space, CancellationToken.None).ConfigureAwait(false)
                       ?? throw new InvalidOperationException($"Could not find Octopus space '{space}'");
        this._spaceCache[space] = resolved;
        return resolved;
    }
}
