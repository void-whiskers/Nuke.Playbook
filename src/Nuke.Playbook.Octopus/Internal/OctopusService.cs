using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common.Git;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Deployment;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.File;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Octopus.Action;
using Nuke.Playbook.Octopus.Cli;
using Nuke.Playbook.Paket;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Versioning;
using Octopus.Client.Model;
using Octopus.Client.Model.BuildInformation;
using Octopus.Client.Model.IssueTrackers;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Octopus.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class OctopusService : IOctopusService
{
    private readonly IBuildContextMutator _buildContext;
    private readonly IFileSystem _fileSystem;
    private readonly IGitClient _gitClient;
    private readonly INugetPushCli _nugetPushCli;
    private readonly INugetService<OctopusFeed> _nugetService;
    private readonly IOctopusClient _octopusClient;
    private readonly PaketSettings _paketSettings;
    private readonly IOctopusSettingsProvider _settingsProvider;
    private readonly ISbomPackages _sbomPackages;

    public OctopusService(IBuildContextMutator buildContext, IOctopusSettingsProvider settingsProvider, IOctopusClient octopusClient, INugetService<OctopusFeed> nugetService, PaketSettings paketSettings, IFileSystem fileSystem,
        IGitClient gitClient, INugetPushCli nugetPushCli, ISbomPackages sbomPackages)
    {
        this._buildContext = buildContext;
        this._settingsProvider = settingsProvider;
        this._octopusClient = octopusClient;
        this._nugetService = nugetService;
        this._paketSettings = paketSettings;
        this._fileSystem = fileSystem;
        this._gitClient = gitClient;
        this._nugetPushCli = nugetPushCli;
        this._sbomPackages = sbomPackages;
    }

    public async Task PushDeploymentPackagesAsync()
    {
        var octopusSettings = this._settingsProvider.Settings;
        var paketPackageDirectory = this._paketSettings.PackageDirectory;
        Log.Debug("Looking for packages in {packagesLocation}/**/*.nupkg", paketPackageDirectory);

        var packageFiles = this._fileSystem.GlobFiles(paketPackageDirectory, "*.nupkg");

        var deploymentPackagesToPublish =
            this._buildContext.ChangedDeploymentPackages()
                .SelectMany(i => i.Actions.Select(dn => new
                {
                    Key = $"{dn.NativeName}.{i.Version.VersionAtBuildTime}",
                    dn.Space,
                }))
                // join on filename - '.nupkg' => package name + version
                .Join(packageFiles,
                    l => l.Key,
                    p => p.NameWithoutExtension,
                    (l, p) => new { Path = p, l.Space }, StringComparer.Ordinal)
                .ToArray();

        Log.Debug("Found {numberOfPackages} to publish.", deploymentPackagesToPublish.Length);

        if (deploymentPackagesToPublish.Length > 0)
        {
            // the built-in feed is space-scoped, and different projects' packages can be
            // configured for different spaces, so push each space's packages separately
            foreach (var group in deploymentPackagesToPublish.GroupBy(p => p.Space, StringComparer.Ordinal))
            {
                var spaceId = await this._octopusClient.ResolveSpaceIdAsync(group.Key).ConfigureAwait(false);
                var paths = group.Select(g => g.Path).ToArray();

                Log.Debug("Pushing {count} package(s) to space '{space}' ({spaceId})", paths.Length, group.Key, spaceId);

                this._nugetPushCli.Push(paths, $"{octopusSettings.OctopusUrl}/{spaceId}/nuget/packages", octopusSettings.OctopusToken);
            }
        }
        else
        {
            Log.Debug("Nothing found to publish at all. ");
        }
    }

    public async Task CreateDeploymentsAsync(string buildInfoLink, GitRepository repository)
    {
        var isReleaseBuild = this._buildContext.IsBuildType(BuildType.Release);
        await this.PushBuildInformationAsync(buildInfoLink, repository, isReleaseBuild).ConfigureAwait(false);

        Log.Debug("Creating octopus project releases.");
        // any build items that have one or more projects to release to
        var releases = BuildReleases(this._buildContext.BuildItems, isReleaseBuild);

        if (releases.Count == 0)
        {
            return;
        }

        var channel = OctopusChannels.For(this._buildContext.BuildType);

        // there's no easy way to split issue notes by project, so every release created in this
        // run gets the same full set of notes attached
        var releaseNotesBody = this._buildContext.ReleaseNotes?.ToReleaseNotesMarkdown() ?? string.Empty;
        Log.Information("Release notes body: {body}", releaseNotesBody);

        // not wired up to an actual deployment yet - captured on each successful release now so
        // the "deploy automatically based on a pr label" work has the label already resolved
        // when it's picked up
        var requestedDeploymentEnvironment = DetermineRequestedDeploymentEnvironment(this._buildContext.PullRequest?.Labels);

        var releaseSummaries = new List<OctopusReleaseSummary>();
        foreach (var release in releases)
        {
            releaseSummaries.Add(await this.CreateReleaseSummaryAsync(release, channel, releaseNotesBody, requestedDeploymentEnvironment).ConfigureAwait(false));
        }

        this._buildContext.SetOctopusReleaseSummaries(releaseSummaries);

        if (releaseSummaries.Any(s => !s.Succeeded))
        {
            throw new ReleaseWorkflowException("One or more octopus projects failed to create successfully!");
        }
    }


    public async Task PromoteAsync(string buildInfoLink, GitRepository repository)
    {
        var octopusSettings = this._settingsProvider.Settings;

        var packagesToPromote = this._buildContext
            .BuildItems
            .OnlyChanged()
            .WithAction<DeploymentPackage>()
            .SelectMany(b => b.Actions.Select(a => new { Versions = b.Version, Artifact = a }))
            .GroupBy(l => l.Artifact.Space, StringComparer.Ordinal)
            .Select(grp => new { Space = grp.Key, Packages = grp.Select(i => new LibraryPromotion { Versions = i.Versions, Artifact = i.Artifact }).ToArray() })
            .ToArray();

        var buildInfoData = this.CreateBuildInformation(buildInfoLink, repository);

        foreach (var spaceSet in packagesToPromote)
        {
            var spaceId = await this._octopusClient.ResolveSpaceIdAsync(spaceSet.Space).ConfigureAwait(false);

            var workingDirectory = this._buildContext.TempDir / "promotion" / "nuget" / "octopus" / spaceId;
            var promotedResults = await this._nugetService.PromoteLibrariesAsync(workingDirectory, spaceSet.Packages).ConfigureAwait(false);

            if (promotedResults != null)
            {
                var paths = this._fileSystem.GlobFiles(promotedResults, "*.nupkg");
                Log.Debug("Pushing {count} package(s) to space '{space}' ({spaceId})", paths.Count, spaceSet.Space, spaceId);

                this._nugetPushCli.Push(paths, $"{octopusSettings.OctopusUrl}/{spaceId}/nuget/packages", octopusSettings.OctopusToken);
            }

            foreach (var package in spaceSet.Packages)
            {
                var packageVersion = package.Versions.VersionAtBuildTime.ReleaseVersion();
                Log.Debug("Pushing build info for package: '{package}' [{version}] - {type}", package.Artifact.NativeFullName, packageVersion, package.Artifact.Type);
                await this._octopusClient.PushBuildInformationAsync(package.Artifact.NativeFullName, packageVersion, buildInfoData).ConfigureAwait(false);
            }
        }
    }

    public async Task PushSbomPackageAsync(string buildInfoLink, GitRepository repository)
    {
        var spaces = await this.SbomSpacesAsync().ConfigureAwait(false);
        var package = spaces.Count == 0 ? null : this._sbomPackages.Pack();
        if (package == null)
        {
            return;
        }

        var octopusSettings = this._settingsProvider.Settings;
        var version = this._buildContext.BuildVersion.VersionAtBuildTime;
        var buildInfoData = this.CreateBuildInformation(buildInfoLink, repository);
        foreach (var space in spaces)
        {
            var spaceId = await this._octopusClient.ResolveSpaceIdAsync(space).ConfigureAwait(false);
            Log.Debug("Pushing {package} to space '{space}' ({spaceId})", package.Name, space, spaceId);
            this._nugetPushCli.Push([package], $"{octopusSettings.OctopusUrl}/{spaceId}/nuget/packages", octopusSettings.OctopusToken);
            await this._octopusClient.PushBuildInformationAsync(this._sbomPackages.PackageId, version, buildInfoData).ConfigureAwait(false);
        }

        // recorded in the candidate's tag only once it is in Octopus: with none recorded, the release makes the bills itself
        this._buildContext.SetSbomPackageVersion(version.ToString());
    }

    // The candidate was pushed to every space, so it is downloaded from the first, changed once, and pushed back to all of them.
    public async Task PromoteSbomPackageAsync(string buildInfoLink, GitRepository repository)
    {
        var id = this._sbomPackages.PackageId;
        var candidate = this._buildContext.SbomPackageVersion;
        var spaces = await this.SbomSpacesAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(candidate) || spaces.Count == 0)
        {
            Log.Warning("There is no {package} package to promote: the release candidate did not record one, or no Octopus deployment process lists it", id);
            return;
        }

        var octopusSettings = this._settingsProvider.Settings;
        var rc = Version.Parse(candidate);
        var firstSpaceId = await this._octopusClient.ResolveSpaceIdAsync(spaces.First()).ConfigureAwait(false);
        var promotion = new LibraryPromotion
        {
            Artifact = new SbomDeploymentPackage { Name = id, Space = spaces.First() },
            Versions = new VersionSet { Original = Version.Empty, Updated = rc },
        };

        var folder = await this._nugetService.PromoteLibrariesAsync(this._buildContext.TempDir / "promotion" / "nuget" / "octopus-sbom" / firstSpaceId, promotion).ConfigureAwait(false);
        if (folder == null)
        {
            return;
        }

        var promoted = folder / $"{id}.{rc.ReleaseVersion()}.nupkg";
        this._sbomPackages.PromoteContents(promoted);

        var buildInfoData = this.CreateBuildInformation(buildInfoLink, repository);
        foreach (var space in spaces)
        {
            var spaceId = await this._octopusClient.ResolveSpaceIdAsync(space).ConfigureAwait(false);
            Log.Debug("Pushing {package} to space '{space}' ({spaceId})", promoted.Name, space, spaceId);
            this._nugetPushCli.Push([promoted], $"{octopusSettings.OctopusUrl}/{spaceId}/nuget/packages", octopusSettings.OctopusToken);
            await this._octopusClient.PushBuildInformationAsync(id, rc.ReleaseVersion(), buildInfoData).ConfigureAwait(false);
        }
    }

    // The spaces where a deployment process lists the bills of materials package, which is the only place it goes. A project lists it in the process of the
    // channel its candidates are released to, or the channel the release goes to, and the candidate and the release are in the same spaces. When no process
    // lists it, nobody uses it: it is not pushed, and the release makes the bills it attaches itself.
    private async Task<IReadOnlyCollection<string>> SbomSpacesAsync()
    {
        var all = this._buildContext.BuildItems.WithAction<OctopusRelease>().SelectMany(i => i.Actions.Select(a => a.Space))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var listing = new List<string>();
        foreach (var space in all)
        {
            if (await this.SpaceListsTheSbomPackageAsync(space).ConfigureAwait(false))
            {
                listing.Add(space);
            }
        }

        if (listing.Count == 0)
        {
            Log.Warning("No Octopus deployment process lists {package}, so it is not pushed: the release will make the software bills of materials it attaches itself", this._sbomPackages.PackageId);
        }

        return listing;
    }

    private async Task<bool> SpaceListsTheSbomPackageAsync(string space)
    {
        var packageId = this._sbomPackages.PackageId;
        var projects = this._buildContext.BuildItems.WithAction<OctopusRelease>()
            .SelectMany(i => i.Actions)
            .Where(a => string.Equals(a.Space, space, StringComparison.Ordinal))
            .Select(a => a.ProjectName)
            .Distinct(StringComparer.Ordinal);

        foreach (var projectName in projects)
        {
            var project = await this._octopusClient.FindProjectAsync(space, projectName).ConfigureAwait(false);
            if (project == null)
            {
                continue;
            }

            var process = await this._octopusClient.GetDeploymentProcessAsync(space, project.DeploymentProcessId).ConfigureAwait(false);
            foreach (var channelName in new[] { OctopusChannels.For(BuildType.ReleaseCandidate), OctopusChannels.For(BuildType.Release) })
            {
                var channel = await this._octopusClient.FindChannelAsync(space, project, channelName).ConfigureAwait(false);
                if (channel == null)
                {
                    continue;
                }

                var template = await this._octopusClient.GetDeploymentTemplateAsync(space, process, channel).ConfigureAwait(false);
                if (template.Packages.Any(p => string.Equals(p.PackageId, packageId, StringComparison.Ordinal)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public async Task<IReadOnlyCollection<string>> ValidateReleaseAsync(string space, string projectName, IReadOnlyCollection<string> producedPackageIds)
    {
        if (await this._octopusClient.FindSpaceIdAsync(space).ConfigureAwait(false) == null)
        {
            return [$"Octopus space '{space}' does not exist"];
        }

        var project = await this._octopusClient.FindProjectAsync(space, projectName).ConfigureAwait(false);
        if (project == null)
        {
            return [$"Octopus project '{projectName}' does not exist in space '{space}'"];
        }

        // a build that never creates a release (a versioning pull request, a promotion) has no channel to check
        var channelName = OctopusChannels.For(this._buildContext.BuildType);
        if (channelName.Length == 0)
        {
            return [];
        }

        var channel = await this._octopusClient.FindChannelAsync(space, project, channelName).ConfigureAwait(false);
        if (channel == null)
        {
            return [$"Octopus project '{projectName}' has no channel '{channelName}' for {this._buildContext.BuildType} builds"];
        }

        var process = await this._octopusClient.GetDeploymentProcessAsync(space, project.DeploymentProcessId).ConfigureAwait(false);
        var template = await this._octopusClient.GetDeploymentTemplateAsync(space, process, channel).ConfigureAwait(false);

        foreach (var unused in OctopusReleaseValidation.UnusedPackages(template.Packages, producedPackageIds))
        {
            Log.Warning("This build produces package '{package}' for octopus project '{projectName}', but its deployment process never uses it", unused, projectName);
        }

        await this.WarmAutomaticEnvironmentsAsync(space, channel).ConfigureAwait(false);

        // the bills of materials are produced for every project that lists them, though no build item of the project makes them
        var produced = this._buildContext.IncludeSbom ? producedPackageIds.Append(this._sbomPackages.PackageId).ToArray() : producedPackageIds;
        return OctopusReleaseValidation.MissingPackages(projectName, channelName, template.Packages, produced);
    }

    public async Task RefreshDeploymentsAsync()
    {
        var octopusUrl = this._settingsProvider.Settings.OctopusUrl;

        // refresh deployment info from octopus - an environment that was still Pending/InProgress
        // when the release was originally created may well have finished by promotion time
        var refreshedSummaries = new List<OctopusReleaseSummary>();
        foreach (var summary in this._buildContext.OctopusReleaseSummaries)
        {
            Log.Information("Refreshing deployment state for {project} @ {version}", summary.ProjectName, summary.Version);

            var project = await this._octopusClient.FindProjectAsync(summary.Space, summary.ProjectName).ConfigureAwait(false);
            var release = project != null && summary.Version != null
                ? await this._octopusClient.FindReleaseByVersionAsync(summary.Space, project, summary.Version).ConfigureAwait(false)
                : null;

            if (project == null || release == null)
            {
                refreshedSummaries.Add(summary);
                continue;
            }

            // summary.Deployments only reflects what was known at release-creation time - which is
            // empty whenever nothing had auto-deployed yet (or the deploy-label environment hadn't
            // resolved). Query octopus for every deployment that actually exists against this
            // release instead of refreshing that (possibly empty) known set.
            var projectDeployments = await this._octopusClient.FindDeploymentsAsync(summary.Space, [project.Id], [], take: 100).ConfigureAwait(false);
            var releaseDeployments = projectDeployments.Where(d => string.Equals(d.ReleaseId, release.Id, StringComparison.Ordinal)).ToArray();

            var refreshedDeployments = new List<OctopusEnvironmentDeployment>();
            foreach (var deployment in releaseDeployments)
            {
                var environment = await this._octopusClient.ResolveEnvironmentAsync(summary.Space, deployment.EnvironmentId).ConfigureAwait(false);
                refreshedDeployments.Add(await this.BuildDeploymentSummaryAsync(summary.Space, deployment, environment, summary.ReleaseLink ?? string.Empty, octopusUrl).ConfigureAwait(false));
            }

            refreshedSummaries.Add(new OctopusReleaseSummary
            {
                ProjectName = summary.ProjectName,
                Space = summary.Space,
                ProjectLink = summary.ProjectLink,
                Version = summary.Version,
                Succeeded = summary.Succeeded,
                ReleaseLink = summary.ReleaseLink,
                Artifacts = summary.Artifacts,
                FailureReason = summary.FailureReason,
                RequestedDeploymentEnvironment = summary.RequestedDeploymentEnvironment,
                Deployments = refreshedDeployments,
            });
        }

        this._buildContext.SetOctopusReleaseSummaries(refreshedSummaries);
    }

    // push build data for all deployment packages that changed
    private async Task PushBuildInformationAsync(string buildInfoLink, GitRepository repository, bool isReleaseBuild)
    {
        var buildInfoData = this.CreateBuildInformation(buildInfoLink, repository);

        var buildInfoPackages = this._buildContext.BuildItems.OnlyChanged().WithAction<IDeploymentArtifact>()
            .SelectMany(i => i.Actions.Select(a => new
            {
                Version = SelectVersion(isReleaseBuild, i.Version.VersionAtBuildTime),
                Id = a.NativeFullName,
                Type = a.Type
            }))
            .DistinctBy(x => x.Id, StringComparer.Ordinal);

        foreach (var package in buildInfoPackages)
        {
            Log.Debug("Pushing build info for package: '{package}' [{version}] - {type}", package.Id, package.Version, package.Type);
            await this._octopusClient.PushBuildInformationAsync(package.Id, package.Version, buildInfoData).ConfigureAwait(false);
        }
    }

    private OctopusBuildInformation CreateBuildInformation(string buildInfoLink, GitRepository repository) =>
        new()
        {
            BuildEnvironment = "Nuke.Playbook",
            Branch = DetermineBranchForBuildInfo(
                this._buildContext.BuildType,
                this._buildContext.BuildVersion.VersionAtBuildTime,
                this._buildContext.PullRequest?.PrId,
                repository.Branch),
            BuildNumber = this._buildContext.BuildVersion.VersionAtBuildTime,
            BuildUrl = buildInfoLink,
            VcsCommitNumber = this._gitClient.GetCurrentCommit(),
            VcsType = "Git",
            VcsRoot = repository.SshUrl,
            Commits = this.GetCommitsForBuildInfo().ToArray(),
        };

    // One project's release: the summary says whether it was created or why not, so a failure here never stops the
    // other projects getting theirs.
    private async Task<OctopusReleaseSummary> CreateReleaseSummaryAsync(OctopusProjectArtifacts release, string channel, string releaseNotesBody, string? requestedDeploymentEnvironment)
    {
        var octopusUrl = this._settingsProvider.Settings.OctopusUrl;
        Log.Debug("Attempting creation of release for '{project}'. Packages {packages}", release.ProjectName, string.Join(", ", release.Artifacts.Select(a => $"{a.Artifact.NativeFullName}[{a.Version}]")));

        var octoProject = await this._octopusClient.FindProjectAsync(release.Space, release.ProjectName).ConfigureAwait(false);
        if (octoProject == null)
        {
            Log.Warning("Could not find octopus project '{projectName}' in space '{space}'. Skipped!", release.ProjectName, release.Space);
            return Skipped(release, $"Octopus project not found in space '{release.Space}'");
        }

        var projectLink = octoProject.Links.TryGetValue("Web", out var projectWebLink)
            ? $"{octopusUrl}{projectWebLink.AsString()}"
            : $"{octopusUrl}/app#/{await this._octopusClient.ResolveSpaceIdAsync(release.Space).ConfigureAwait(false)}/projects/{octoProject.Slug}";

        var deployChannel = await this._octopusClient.FindChannelAsync(release.Space, octoProject, channel).ConfigureAwait(false);
        if (deployChannel == null)
        {
            Log.Warning("Could not find channel '{channel}' in octopus project '{projectName}'. Skipped!", channel, release.ProjectName);
            return Skipped(release, $"Octopus channel '{channel}' not found in project", projectLink);
        }

        var process = await this._octopusClient.GetDeploymentProcessAsync(release.Space, octoProject.DeploymentProcessId).ConfigureAwait(false);
        var template = await this._octopusClient.GetDeploymentTemplateAsync(release.Space, process, deployChannel).ConfigureAwait(false);
        Log.Debug("Template for '{project}' contains package references: {packages}", release.ProjectName, string.Join(", ", template.Packages.Select(p => p.PackageId).Distinct(StringComparer.Ordinal)));
        var releaseVersion = DetermineReleaseVersion(
            template.Packages.Count,
            this._buildContext.BuildVersion.VersionAtBuildTime,
            release.Artifacts);

        var existing = await this._octopusClient.FindReleaseByVersionAsync(release.Space, octoProject, releaseVersion).ConfigureAwait(false);
        if (existing != null)
        {
            // a retried release finds the release a failed run already made: that is the release wanted, so it is done
            Log.Information("Release already exists for project '{projectName}' ({channel}) [{version}], so there is nothing to create", release.ProjectName, channel, releaseVersion);
            return this.AlreadyCreated(release, existing, projectLink, releaseVersion);
        }

        var target = new ReleaseTarget(release, octoProject, projectLink, deployChannel, template, releaseVersion);
        Log.Debug("Creating octopus release for project '{projectName}' ({channel}) [{version}]", release.ProjectName, channel, releaseVersion);
        return await this.TryCreateReleaseAsync(target, releaseNotesBody, requestedDeploymentEnvironment).ConfigureAwait(false);
    }

    private OctopusReleaseSummary AlreadyCreated(OctopusProjectArtifacts release, ReleaseResource existing, string? projectLink, string version)
    {
        var releaseLink = existing.Links.TryGetValue("Web", out var webLink)
            ? $"{this._settingsProvider.Settings.OctopusUrl}{webLink.AsString()}"
            : null;

        return new OctopusReleaseSummary
        {
            ProjectName = release.ProjectName,
            Space = release.Space,
            ProjectLink = projectLink,
            Version = version,
            ReleaseLink = releaseLink,
            Artifacts = existing.SelectedPackages.Select(p => new OctopusReleaseArtifact
            {
                Name = p.ActionName,
                Version = p.Version,
                ReferenceName = p.PackageReferenceName,
                Emoji = "📦",
            }).ToArray(),
        };
    }

    private static OctopusReleaseSummary Skipped(OctopusProjectArtifacts release, string reason, string? projectLink = null, string? version = null) =>
        new()
        {
            ProjectName = release.ProjectName,
            Space = release.Space,
            ProjectLink = projectLink,
            Version = version,
            Succeeded = false,
            FailureReason = reason,
        };

    [SuppressMessage("Design", "CA1031", Justification = "A failure creating one project's release is logged and counted so every other project still gets its release; the build fails afterwards with the count")]
    private async Task<OctopusReleaseSummary> TryCreateReleaseAsync(ReleaseTarget target, string releaseNotesBody, string? requestedDeploymentEnvironment)
    {
        try
        {
            var (octoRelease, emojiByReferenceName) = await this.CreateReleaseResourceAsync(target, releaseNotesBody).ConfigureAwait(false);
            var releaseLink = octoRelease.Links.TryGetValue("Web", out var webLink)
                ? $"{this._settingsProvider.Settings.OctopusUrl}{webLink.AsString()}"
                : $"{this._settingsProvider.Settings.OctopusUrl}/app#/{target.Channel.SpaceId}/releases/{octoRelease.Id}";

            var environmentDeployments = await this.DeployReleaseAsync(target, octoRelease, releaseLink, requestedDeploymentEnvironment).ConfigureAwait(false);

            return new OctopusReleaseSummary
            {
                ProjectName = target.Release.ProjectName,
                Space = target.Release.Space,
                ProjectLink = target.ProjectLink,
                Version = target.Version,
                ReleaseLink = releaseLink,
                Artifacts = octoRelease.SelectedPackages.Select(p => new OctopusReleaseArtifact
                {
                    Name = p.ActionName,
                    Version = p.Version,
                    ReferenceName = p.PackageReferenceName,
                    Emoji = emojiByReferenceName.GetValueOrDefault((p.ActionName, p.PackageReferenceName), "📦"),
                }).ToArray(),
                RequestedDeploymentEnvironment = requestedDeploymentEnvironment,
                Deployments = environmentDeployments,
            };
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to create octopus project '{projectName}'", target.Release.ProjectName);
            return new OctopusReleaseSummary
            {
                ProjectName = target.Release.ProjectName,
                Space = target.Release.Space,
                Version = target.Version,
                Succeeded = false,
                FailureReason = e.Message,
            };
        }
    }

    // every deployment artifact in the build, changed or not, by package id: an unchanged item is at the version it was last released at
    private Dictionary<string, (Version Version, string Emoji)> CurrentArtifactVersions()
    {
        var isReleaseBuild = this._buildContext.IsBuildType(BuildType.Release);
        var current = new Dictionary<string, (Version Version, string Emoji)>(StringComparer.Ordinal);
        foreach (var item in this._buildContext.BuildItems.WithAction<IDeploymentArtifact>())
        {
            foreach (var artifact in item.Actions)
            {
                current[artifact.NativeFullName] = (SelectVersion(isReleaseBuild, item.Version.VersionAtBuildTime), artifact.Emoji);
            }
        }

        // the bills of materials are a deployment package of every project that lists it, at the version of the build that made them
        if (this._buildContext.IncludeSbom && this._buildContext.IsBuildType(BuildType.ReleaseCandidate, BuildType.Release))
        {
            current[this._sbomPackages.PackageId] = (SelectVersion(isReleaseBuild, this._buildContext.BuildVersion.VersionAtBuildTime), "📜");
        }

        return current;
    }

    private async Task<(ReleaseResource Release, IReadOnlyDictionary<(string ActionName, string PackageReferenceName), string> EmojiByReferenceName)> CreateReleaseResourceAsync(ReleaseTarget target, string releaseNotesBody)
    {
        // Octopus's own SelectedPackages response (used below to build the artifact list)
        // only carries StepName/ActionName/PackageReferenceName/Version - no PackageId - so
        // it can't be re-joined back to our build artifacts after the fact. Capture the
        // per-type emoji (📦 NuGet, 🐳 Docker, etc.) here instead, while we still have both
        // sides of the join available. PackageReferenceName is only unique *within* a step
        // (often the same default value, e.g. "package", across every step that deploys a
        // single package) so it's keyed by (ActionName, PackageReferenceName) together.
        var changed = target.Release.Artifacts.ToDictionary(a => a.Artifact.NativeFullName, a => (Version: a.Version, a.Artifact.Emoji), StringComparer.Ordinal);

        // A package the deployment process uses that this build did not change still has to be given a version, or Octopus refuses the release: it is
        // released at the version it has now.
        var unchanged = this.CurrentArtifactVersions();
        var selectedPackages = target.Template
            .Packages
            .Select(p => (Package: p, Found: changed.TryGetValue(p.PackageId, out var c) ? c : unchanged.GetValueOrDefault(p.PackageId)))
            .Where(p => p.Found != default)
            .Select(p => new
            {
                p.Package.ActionName,
                p.Package.PackageReferenceName,
                Version = p.Found.Version.ToString(),
                p.Found.Emoji,
            })
            .ToList();

        var emojiByReferenceName = selectedPackages.ToDictionary(p => (p.ActionName, p.PackageReferenceName), p => p.Emoji);

        var octoRelease = await this._octopusClient.CreateReleaseAsync(target.Release.Space, new ReleaseResource
        {
            ChannelId = target.Channel.Id,
            Version = target.Version,
            ProjectId = target.Project.Id,
            SpaceId = target.Channel.SpaceId,
            ReleaseNotes = releaseNotesBody,
            SelectedPackages = selectedPackages
                .Select(p => new SelectedPackage
                {
                    Version = p.Version,
                    ActionName = p.ActionName,
                    PackageReferenceName = p.PackageReferenceName
                })
                .ToList()
        }).ConfigureAwait(false);
        Log.Information("Release created for '{project}' with versions: {versions}", target.Release.ProjectName,
            string.Join(", ", octoRelease.SelectedPackages.Select(p => $"{p.ActionName}:{p.PackageReferenceName}[{p.Version}]")));

        return (octoRelease, emojiByReferenceName);
    }

    // the channel's lifecycle may auto-deploy this release to one or more environments the moment it's created - work
    // out which, and try to find the deployment task Octopus creates for each so the PR comment can link straight to it
    private async Task<List<OctopusEnvironmentDeployment>> DeployReleaseAsync(ReleaseTarget target, ReleaseResource octoRelease, string releaseLink, string? requestedDeploymentEnvironment)
    {
        var space = target.Release.Space;
        var lifecycle = await this._octopusClient.GetLifecycleAsync(space, target.Channel.LifecycleId).ConfigureAwait(false);
        var firstPhase = lifecycle.Phases.FirstOrDefault();
        var environmentDeployments = new List<OctopusEnvironmentDeployment>();

        if (firstPhase != null)
        {
            foreach (var environmentId in firstPhase.AutomaticDeploymentTargets)
            {
                var environment = await this._octopusClient.ResolveEnvironmentAsync(space, environmentId).ConfigureAwait(false);
                environmentDeployments.Add(await this.ResolveDeploymentAsync(space, target.Project, octoRelease, environment, releaseLink, this._settingsProvider.Settings.OctopusUrl).ConfigureAwait(false));
            }
        }

        // deploy to whatever environment was requested via the "deploy:{environment}" PR
        // label - but only if the lifecycle isn't already auto-deploying there, otherwise
        // we'd kick off a second, redundant deployment of the same release/environment
        if (requestedDeploymentEnvironment != null && environmentDeployments.All(d => !string.Equals(d.EnvironmentName, requestedDeploymentEnvironment, StringComparison.OrdinalIgnoreCase)))
        {
            var requested = await this.DeployToRequestedEnvironmentAsync(target, octoRelease, releaseLink, requestedDeploymentEnvironment).ConfigureAwait(false);
            if (requested != null)
            {
                environmentDeployments.Add(requested);
            }
        }

        return environmentDeployments;
    }

    private async Task<OctopusEnvironmentDeployment?> DeployToRequestedEnvironmentAsync(ReleaseTarget target, ReleaseResource octoRelease, string releaseLink, string requestedDeploymentEnvironment)
    {
        var space = target.Release.Space;
        var targetEnvironment = await this._octopusClient.FindEnvironmentByNameAsync(space, requestedDeploymentEnvironment).ConfigureAwait(false);

        if (targetEnvironment == null)
        {
            Log.Warning("Requested deployment environment '{environment}' not found for project '{project}' in space '{space}'. Skipped!", requestedDeploymentEnvironment, target.Release.ProjectName, space);
            return null;
        }

        var deployment = await this._octopusClient.CreateDeploymentAsync(space, new DeploymentResource
        {
            ReleaseId = octoRelease.Id,
            ProjectId = target.Project.Id,
            EnvironmentId = targetEnvironment.Id,
            ChannelId = target.Channel.Id,
            SpaceId = target.Channel.SpaceId,
        }).ConfigureAwait(false);

        Log.Information("Triggered deployment of '{project}' release [{version}] to '{environment}' (requested via PR label)", target.Release.ProjectName, target.Version, targetEnvironment.Name);

        var deploymentLink = deployment.Links.TryGetValue("Web", out var deploymentWebLink)
            ? $"{this._settingsProvider.Settings.OctopusUrl}{deploymentWebLink.AsString()}"
            : releaseLink;

        return new OctopusEnvironmentDeployment
        {
            EnvironmentName = targetEnvironment.Name,
            Link = deploymentLink,
            State = OctopusDeploymentState.InProgress,
        };
    }

    // the environments the channel's lifecycle deploys to automatically are looked up for every release created, so fetch them now
    private async Task WarmAutomaticEnvironmentsAsync(string space, ChannelResource channel)
    {
        if (string.IsNullOrEmpty(channel.LifecycleId))
        {
            return;
        }

        var lifecycle = await this._octopusClient.GetLifecycleAsync(space, channel.LifecycleId).ConfigureAwait(false);
        foreach (var environmentId in lifecycle.Phases.FirstOrDefault()?.AutomaticDeploymentTargets ?? [])
        {
            await this._octopusClient.ResolveEnvironmentAsync(space, environmentId).ConfigureAwait(false);
        }
    }

    // Octopus creates the auto-deploy's deployment task asynchronously as a side effect of release creation,
    // so it may not exist yet the instant CreateReleaseAsync returns - poll briefly before giving up. Once found,
    // an in-progress task (queued/executing/cancelling) is distinguished from a completed one (any terminal
    // state) so the PR comment can show a "still running" marker; a task that never appears within the retry
    // window links at the release overview page instead, which lists every environment's status live.
    private async Task<OctopusEnvironmentDeployment> ResolveDeploymentAsync(string space, ProjectResource project, ReleaseResource release, EnvironmentResource environment, string releaseLink, string octopusUrl)
    {
        const int maxAttempts = 3;
        const int delayMilliseconds = 1500;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var deployments = await this._octopusClient.FindDeploymentsAsync(space, [project.Id], [environment.Id], take: 10).ConfigureAwait(false);
            var deployment = deployments.OrderByDescending(d => d.Created).FirstOrDefault(d => string.Equals(d.ReleaseId, release.Id, StringComparison.Ordinal));

            if (deployment != null)
            {
                return await this.BuildDeploymentSummaryAsync(space, deployment, environment, releaseLink, octopusUrl).ConfigureAwait(false);
            }

            if (attempt < maxAttempts)
            {
                await Task.Delay(delayMilliseconds).ConfigureAwait(false);
            }
        }

        return new OctopusEnvironmentDeployment
        {
            EnvironmentName = environment.Name,
            Link = releaseLink,
            State = OctopusDeploymentState.Pending,
        };
    }

    private async Task<OctopusEnvironmentDeployment> BuildDeploymentSummaryAsync(string space, DeploymentResource deployment, EnvironmentResource environment, string releaseLink, string octopusUrl)
    {
        var task = await this._octopusClient.GetDeploymentTaskAsync(space, deployment).ConfigureAwait(false);
        var deploymentLink = deployment.Links.TryGetValue("Web", out var webLink)
            ? $"{octopusUrl}{webLink.AsString()}"
            : releaseLink;

        return new OctopusEnvironmentDeployment
        {
            EnvironmentName = environment.Name,
            Link = deploymentLink,
            State = MapDeploymentState(task.State),
        };
    }

    private IEnumerable<Commit> GetCommitsForBuildInfo()
    {
        var baseBranch = $"origin/{this._buildContext.BaseBranch}";
        var head = "HEAD";

        // during a PR build, HEAD may be a synthetic merge-preview commit rather than the PR's own tip -
        // diff against the PR's actual source branch instead, so every commit in the PR is picked up rather
        // than just the merge commit itself (a two-dot range against the real source, not three-dot vs HEAD)
        if (this._buildContext.PullRequest != null)
        {
            head = $"origin/{this._buildContext.PullRequest.Source}";
        }

        return this._gitClient.GetCommits($"{baseBranch}..{head}")
            .Select(c => new Commit { Id = c.Id, Comment = c.Subject });
    }

    // a release build promotes every artifact to its release version; anything else (branch/PR/RC)
    // keeps whatever version was calculated for this build.
    private static Version SelectVersion(bool isReleaseBuild, Version versionAtBuildTime) =>
        isReleaseBuild ? versionAtBuildTime.ReleaseVersion() : versionAtBuildTime;

    // convention: a PR label like "deploy:staging" requests automatic deployment to the "staging"
    // environment once that's wired up. Only meaningful for GitHub-hosted PR builds today (Azure
    // PrInfo carries no labels).
    private static string? DetermineRequestedDeploymentEnvironment(IReadOnlyCollection<string>? labels)
    {
        const string labelPrefix = "deploy:";

        var label = labels?.FirstOrDefault(l => l.StartsWith(labelPrefix, StringComparison.OrdinalIgnoreCase));

        return label?[labelPrefix.Length..];
    }

    // a release build tags build info with its own release version; a PR build tags it with the
    // synthetic pull/<number> "branch" so it's traceable in Octopus without a real git branch to
    // point at (PR builds never push their own branch).
    private static string DetermineBranchForBuildInfo(BuildType buildType, string buildVersionAtBuildTime, string? pullRequestId, string? repositoryBranch)
    {
        if (buildType == BuildType.Release)
        {
            return buildVersionAtBuildTime;
        }

        if (pullRequestId != null)
        {
            return $"pull/{pullRequestId}";
        }

        return repositoryBranch ?? throw new BuildConfigurationException("The repository is not on a branch, so there is nothing to tag the octopus build information with");
    }

    private static OctopusDeploymentState MapDeploymentState(TaskState state) => state switch
    {
        TaskState.Queued or TaskState.Executing => OctopusDeploymentState.InProgress,
        TaskState.Failed or TaskState.Cancelling or TaskState.Canceled or TaskState.TimedOut => OctopusDeploymentState.Failed,
        TaskState.Success => OctopusDeploymentState.Completed,
        _ => OctopusDeploymentState.Failed
    };

    // a release with more than one artifact (or, degenerate case, a deployment process with no
    // package steps at all) uses the overall build version for the release in octopus; a release
    // deploying a single artifact uses that artifact's own version instead. Takes the artifact
    // collection itself (rather than a pre-extracted single version) so .Single() is only ever
    // evaluated in the branch that's actually deploying exactly one artifact.
    private static string DetermineReleaseVersion(int templatePackageCount, string buildVersionAtBuildTime, IReadOnlyCollection<OctopusProjectArtifact> artifacts) =>
        templatePackageCount is > 1 or 0
            ? buildVersionAtBuildTime
            : artifacts.Single().Version.ToString();

    // any changed build item that has one or more octopus projects to release to, grouped by
    // (project, space) since the same project/space pair can be targeted by more than one build item.
    private static IReadOnlyCollection<OctopusProjectArtifacts> BuildReleases(IBuildItemsCollection buildItems, bool isReleaseBuild) =>
        buildItems
            .OnlyChanged()
            .ContainsAction<OctopusRelease>()
            .SelectMany(v => v.ExtractActions<OctopusRelease>().Select(r => new { Item = v, Release = r }))
            .GroupBy(i => (i.Release.ProjectName, i.Release.Space),
                i => i.Item.ExtractActions<IDeploymentArtifact>().Select(a => new OctopusProjectArtifact
                {
                    Version = SelectVersion(isReleaseBuild, i.Item.Version.VersionAtBuildTime),
                    Artifact = a
                }))
            .Select(grp => new OctopusProjectArtifacts
            {
                ProjectName = grp.Key.ProjectName,
                Space = grp.Key.Space,
                Artifacts = grp.SelectMany(i => i).ToArray()
            })
            .ToArray();

    private sealed record ReleaseTarget(OctopusProjectArtifacts Release, ProjectResource Project, string ProjectLink, ChannelResource Channel, ReleaseTemplateResource Template, string Version);
}
