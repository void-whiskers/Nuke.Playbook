using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Abstractions;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.Utilities;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Extension;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Internal.Github;
using Nuke.Playbook.Internal.Github.Content;
using Nuke.Playbook.Internal.Models;
using Nuke.Playbook.Versioning;
using Serilog;
using WenceyWang.FIGlet;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class CoreService : ICoreService
{
    private readonly IBuildContextMutator _buildContext;
    private readonly IBuildComponentRegistry _componentRegistry;
    private readonly IBuildEnvironment _environment;
    private readonly IFileRegistry _fileRegistry;
    private readonly IFileSystem _fileSystem;
    private readonly IGitClient _gitClient;
    private readonly IGithubClient _githubClient;

    public CoreService(IBuildEnvironment environment, IBuildContextMutator buildContext, IBuildComponentRegistry componentRegistry, IFileRegistry fileRegistry, IGitClient gitClient, IFileSystem fileSystem, IGithubClient githubClient)
    {
        this._environment = environment;
        this._buildContext = buildContext;
        this._componentRegistry = componentRegistry;
        this._fileRegistry = fileRegistry;
        this._gitClient = gitClient;
        this._fileSystem = fileSystem;
        this._githubClient = githubClient;
    }

    public async Task ReleaseMajorAsync()
    {
        var majorVersion = this._buildContext.BuildVersion.VersionAtBuildTime;

        // exactly one release-x.x.x branch should exist at a time - the branch-swap-and-delete
        // dance CoreWorkflowTasks does after every ordinary release guarantees this
        var releaseBranches = this._gitClient.GetRemoteBranches("release-*").ToArray();

        Assert.True(releaseBranches.Length == 1,
            $"Expected exactly one release-x.x.x branch, found {releaseBranches.Length}: {string.Join(", ", releaseBranches)}");
        var currentReleaseBranch = releaseBranches[0];
        var nextReleaseBranch = $"release-{majorVersion.Major}.{majorVersion.Minor}.{majorVersion.Patch}";

        if (string.Equals(currentReleaseBranch, nextReleaseBranch, StringComparison.OrdinalIgnoreCase))
        {
            Log.Warning("Major release already exists: {existingRelease}, nothing to do", currentReleaseBranch);
            return;
        }

        this._gitClient.Fetch(currentReleaseBranch);

        Log.Information("Cutting major release branch {branch} from {current}", nextReleaseBranch, currentReleaseBranch);
        this._gitClient.Push($"origin/{currentReleaseBranch}:refs/heads/{nextReleaseBranch}");

        switch (this._environment.Ci)
        {
            case GitHubCiHost githubActions:
                Log.Debug("Setting {branch} as the default branch", nextReleaseBranch);
                await this._githubClient.SetDefaultBranchAsync(githubActions.Repository, nextReleaseBranch, this._environment.RepoToken).ConfigureAwait(false);
                Log.Debug("Retargeting open PRs from {old} to {new}", currentReleaseBranch, nextReleaseBranch);
                await this._githubClient.RetargetOpenPullRequestsAsync(githubActions.Repository, currentReleaseBranch, nextReleaseBranch, this._environment.RepoToken).ConfigureAwait(false);
                Log.Debug("Deleting superseded release branch {branch}", currentReleaseBranch);
                this._gitClient.DeleteRemoteRef(currentReleaseBranch);
                break;
            case AzureCiHost:
                // TODO(#5): default branch swap not supported for Azure DevOps repos yet
                break;
        }
    }

    // manually triggered hotfix branch cut - creates release-x.x.x from main's HEAD for the current
    // released version bumped by a patch. Does not swap the default branch (the primary release-x.x.x
    // branch stays the one under active development). Pushed via whatever credential the job's checkout
    // is already using (deliberately not RepoToken) so the branch creation itself doesn't trigger a
    // build - CI only kicks in once real fix commits land on it.
    public void ReleaseHotFix()
    {
        var hotfixVersion = this._buildContext.BuildVersion.VersionAtBuildTime;
        var baseBranch = this._buildContext.BaseBranch;
        var hotfixBranch = $"release-{hotfixVersion.Major}.{hotfixVersion.Minor}.{hotfixVersion.Patch}";

        var alreadyExists = this._gitClient.GetRemoteBranches(hotfixBranch).Count != 0;

        if (alreadyExists)
        {
            Log.Warning("Hotfix branch already exists: {branch}, nothing to do", hotfixBranch);
            return;
        }

        Log.Information("Cutting hotfix branch {branch} from {base}", hotfixBranch, baseBranch);
        this._gitClient.Push($"origin/{baseBranch}:refs/heads/{hotfixBranch}");
    }

    public async Task CleanupAsync()
    {
        // cleanup
        Log.Information("Cleaning up after ourselves");
        this._fileRegistry.ResetChanges();

        if (this._buildContext.PullRequest is { } pullRequest)
        {
            Log.Information("Attempting to post results to pr comments in tone: {tone}", this._buildContext.Tone);
            this._buildContext.TryGetReleaseNoteInfo(out var releaseNotes);
            releaseNotes ??= new ReleaseNotesSummary { Components = [], Notes = [] };

            switch (this._environment.Ci)
            {
                case GitHubCiHost githubActions:
                    var prNumber = int.Parse(pullRequest.PrId, CultureInfo.InvariantCulture);
                    var buildNumberLink = $"[{this._buildContext.BuildVersion.VersionAtBuildTime}]({githubActions.RunLink})";
                    var commentBody = releaseNotes.ToPrComment<GithubContent>(
                        this._environment.IsSucceeding,
                        this._buildContext.UnitTestSummaries,
                        this._buildContext.IntegrationTestSummaries,
                        this._buildContext.DatabaseVerificationSummaries,
                        buildNumberLink,
                        this._buildContext.OctopusReleaseSummaries,
                        this._buildContext.Tone,
                        this._buildContext.BuildType);

                    await this._githubClient.UpsertPrCommentAsync(githubActions.Repository, prNumber, commentBody, githubActions.Token).ConfigureAwait(false);
                    break;
                case AzureCiHost:
                    Log.Information("Nuke.Playbook does not support PR comments on AzureDevOps (yet?)");
                    break;
            }
        }
    }

    public async Task RunWorkflowTasksAsync()
    {
        if (!this._buildContext.TryGetReleaseNoteInfo(out var releaseNotes))
        {
            throw new ReleaseWorkflowException("No release notes info available unable to execute workflow tasks");
        }

        // store lookup of relative path to build item folder => version in json
        // when we are running a release/promotion workflow use the intended release version
        var buildData = new BuildTagData
        {
            Components =
                this._buildContext.BuildItems
                    .Where(i => !i.HasAction<IUnversioned>())
                    .Select(i => new BuildItemVersionData
                    {
                        RelativePath = this._environment.RootDirectory.GetRelativePathTo(i.ItemFolder),
                        Version = this._buildContext.IsBuildType(BuildType.Release) ? i.Version.VersionAtBuildTime.ReleaseVersion() : i.Version.VersionAtBuildTime,
                    })
                    .ToArray(),
            Releases = this._buildContext.OctopusReleaseSummaries.Where(s => s.Succeeded).ToArray(),
        };

        switch (this._buildContext.BuildType)
        {
            case BuildType.ReleaseCandidate when this._environment.IsSucceeding:
                this.TagCandidateComponents(buildData);
                break;
            case BuildType.Release when this._environment.IsSucceeding:
                await this.ReleaseAsync(WithoutOctopusInfo(buildData), releaseNotes).ConfigureAwait(false);
                break;
            case BuildType.PullRequest or BuildType.VersioningPullRequest:
                // a VersioningPullRequest (release-x.x.x => main) is what determines the version
                // that's about to be released - tag it as "vnext" so the tag build triggered by
                // merging this PR knows what version to release, without needing to re-derive it
                if (this._buildContext.BuildType == BuildType.VersioningPullRequest && this._environment.IsSucceeding)
                {
                    this.TagNextVersion(WithoutOctopusInfo(buildData));
                }

                break;
        }
    }

    /// <summary>
    /// Everything between "the build version is known" and "targets can run": discover the build
    /// items, work out what changed, version the components, prepare the release notes. Each stage
    /// takes what the previous one returned, so the order is enforced by the data flow rather than
    /// by target ordering. The context is updated as each result lands because build components
    /// (run inside CalculateComponents) can read it.
    /// </summary>
    public async Task PrepareBuildAsync()
    {
        var intermediateItems = await this.CreateIntermediateItemsAsync().ConfigureAwait(false);
        this._buildContext.SetIntermediateBuildItems(intermediateItems);

        var changeSummary = await this.GetChangeSummaryAsync().ConfigureAwait(false);
        this._buildContext.SetChangeSummary(changeSummary);

        var buildItems = this.CalculateComponents(intermediateItems, changeSummary);
        this._buildContext.SetBuildItemsCollection(buildItems);

        await this.PrepareReleaseNotesAsync(buildItems, changeSummary).ConfigureAwait(false);
    }

    [SuppressMessage("Security", "CA5394", Justification = "The roll decides which banner is printed, nothing that needs to be unpredictable")]
    public void SetFinalMessage()
    {
        var succeeding = this._environment.IsSucceeding;
        var version = this._buildContext.BuildVersion.VersionAtBuildTime;
        var context = new ArtContext
        {
            Choice = ArtChoices.For(this._buildContext.BuildType, version),
            Succeeding = succeeding,
            Now = DateTimeOffset.UtcNow,
            IsLocalBuild = !this._environment.IsServerBuild,
            BuildNumber = int.TryParse(version.Build, NumberStyles.None, CultureInfo.InvariantCulture, out var buildNumber) ? buildNumber : 0,
            Luck = Random.Shared.NextDouble(),
        };
        var art = this._buildContext.Gallery.Choose(context);
        this._environment.FinalMessage = succeeding
            ? $"{art}\r\n{new AsciiArt($"    {this._buildContext.Title}")}\r\n                            v{this._buildContext.BuildVersion.VersionAtBuildTime}\r\n\r\n"
            : art;
    }

    // remove octopus info for releases
    private static BuildTagData WithoutOctopusInfo(BuildTagData buildData) =>
        new()
        {
            Components = buildData.Components
        };

    // when we are building an RC and we have passed we need to record the current rc package versions to a tag for the versioning pr to pick up.
    private void TagCandidateComponents(BuildTagData buildData)
    {
        var candidateVersion = this._buildContext.BuildVersion.VersionAtBuildTime;
        var eventualTagVersion = candidateVersion.ReleaseVersion();
        var candidateComponentsTag = $"{eventualTagVersion}-components";
        Log.Debug("Updating candidate component version tag");
        this._gitClient.CreateTag(candidateComponentsTag, buildData.ToJson());
        this._gitClient.Push(candidateComponentsTag, force: true);
    }

    private void TagNextVersion(BuildTagData buildData)
    {
        var vnextTag = $"vnext-{this._buildContext.BuildVersion.VersionAtBuildTime.ReleaseVersion()}";
        // clear out any stale vnext tag(s) first - only one should ever exist at a time
        var existingVnextTags = this._gitClient.GetTagRefs("vnext-*").Select(t => t.TrimStart("refs/tags/"));

        foreach (var existingVnextTag in existingVnextTags)
        {
            Log.Debug("Removing stale vnext tag {tag}", existingVnextTag);
            this._gitClient.DeleteRemoteRef(existingVnextTag);
        }

        Log.Debug("Tagging {vnextTag} ready for release", vnextTag);
        // ensure the vnext tag lands on main not on the pr branch
        this._gitClient.CreateTag(vnextTag, buildData.ToJson(), $"origin/{this._buildContext.BaseBranch}");
        this._gitClient.Push(vnextTag);
    }

    private async Task ReleaseAsync(BuildTagData buildData, ReleaseNotesSummary releaseNotes)
    {
        Log.Information("Release build detected, running versioning actions");
        var version = this._buildContext.BuildVersion.VersionAtBuildTime.ToString();
        var markdown = releaseNotes.ToMarkdown(includeArtifacts: true);
        Log.Debug("Updating component version tag");
        this._gitClient.CreateTag("component-versions", buildData.ToJson());
        this._gitClient.Push("component-versions", force: true);
        Log.Debug("Creating release tag {tag} @ {commit}", version, this._environment.Repository.Commit);
        this._gitClient.CreateTag(version, markdown);
        this._gitClient.Push(version);
        var existingCandidateComponentsTag = $"{version}-components";
        Log.Debug("Removing stale version components tag {tag}", existingCandidateComponentsTag);
        this._gitClient.DeleteRemoteRef(existingCandidateComponentsTag);

        // the tag alone doesn't surface in the Releases tab - create the host's release object too
        switch (this._environment.Ci)
        {
            case GitHubCiHost githubActions:
                Log.Debug("Creating GitHub release {tag}", version);
                await this._githubClient.CreateReleaseAsync(githubActions.Repository, version, version, markdown, githubActions.Token).ConfigureAwait(false);
                await this.HandOverToNextReleaseBranchAsync(githubActions.Repository).ConfigureAwait(false);
                break;
            case AzureCiHost:
                // TODO(#6): create an Azure DevOps release with the notes attached
                break;
        }

        Log.Debug("Removing vnext tag ready for next release");
        this._gitClient.DeleteRemoteRef($"vnext-{version}");
    }

    // the release branch we just merged (release-{version}) was the default
    // branch throughout its development, so it can't be auto-deleted on merge -
    // cut the next release branch, hand default-branch status over to it, then
    // it's finally safe to delete the one we just released. Releasing a hotfix is the
    // other case: the primary release branch is already open and already the default,
    // so there is nothing to cut or hand over - only the hotfix branch to delete.
    private async Task HandOverToNextReleaseBranchAsync(string repository)
    {
        var releaseVersion = this._buildContext.BuildVersion.VersionAtBuildTime;
        var nextReleaseVersion = releaseVersion.ApplyBump(VersionBump.Minor);
        var nextReleaseBranch = $"release-{nextReleaseVersion.Major}.{nextReleaseVersion.Minor}.{nextReleaseVersion.Patch}";
        var mergedReleaseBranch = $"release-{releaseVersion.Major}.{releaseVersion.Minor}.{releaseVersion.Patch}";
        if (this._gitClient.GetRemoteBranches(nextReleaseBranch).Count != 0)
        {
            Log.Debug("Next release branch {branch} already exists, not creating it", nextReleaseBranch);
        }
        else
        {
            Log.Information("Creating next release branch {branch}", nextReleaseBranch);
            this._gitClient.Push($"HEAD:refs/heads/{nextReleaseBranch}");
        }

        var defaultBranch = await this._githubClient.GetDefaultBranchAsync(repository, this._environment.RepoToken).ConfigureAwait(false);
        if (string.Equals(defaultBranch, nextReleaseBranch, StringComparison.OrdinalIgnoreCase))
        {
            Log.Debug("{branch} is already the default branch", nextReleaseBranch);
        }
        else
        {
            Log.Debug("Setting {branch} as the default branch", nextReleaseBranch);
            await this._githubClient.SetDefaultBranchAsync(repository, nextReleaseBranch, this._environment.RepoToken).ConfigureAwait(false);
        }

        Log.Debug("Deleting merged release branch {branch}", mergedReleaseBranch);
        this._gitClient.DeleteRemoteRef(mergedReleaseBranch);
    }

    private ImmutableArray<VersionedBuildItem> CalculateComponents(ImmutableArray<BuildItem> intermediateItems, ChangeSummary changeSummary)
    {
        // work out what files have changed and grab base version info from a json tag
        var baseVersions = this.ReadBaseVersions(intermediateItems);

        // if this is a versioning pr or release build we have a tag telling us the calculated versions so we don't need to work it out based on file changes.
        var finalVersions = this._buildContext.IsBuildType(BuildType.VersioningPullRequest, BuildType.Release)
            ? this.VersionsFromTag(baseVersions)
            : this.VersionsFromChanges(baseVersions, changeSummary);

        this.LogVersions(finalVersions);
        return finalVersions;
    }

    // parse base versions from content and associate with build item via absolute path
    private HashSet<VersionedBuildItem> ReadBaseVersions(ImmutableArray<BuildItem> intermediateItems)
    {
        BuildTagData baseData = this.ReadTagData("component-versions");

        return intermediateItems
            .LeftJoin(baseData
                .Components
                .Select(k => new { ItemFolder = this._environment.RootDirectory / k.RelativePath, Version = Version.Parse(k.Version) }), i => i.ItemFolder, v => v.ItemFolder, (i, v) =>
            {
                var version = new VersionSet
                {
                    Original = v?.Version ?? Version.Empty,
                    Updated = null
                };

                return i.AsVersioned(version);
            })
            .ToHashSet();
    }

    private ImmutableArray<VersionedBuildItem> VersionsFromTag(HashSet<VersionedBuildItem> baseVersions)
    {
        var tagName = this._buildContext.BuildType switch
        {
            BuildType.VersioningPullRequest => $"{this._buildContext.PullRequest!.Source.Replace("release-", string.Empty, StringComparison.Ordinal)}-components",
            // only a versioning pull request or a release build gets here (CalculateComponents guards the call), so this is the release
            _ => $"vnext-{this._buildContext.BuildVersion.VersionAtBuildTime.ReleaseVersion()}",
        };

        var buildData = this.ReadTagData(tagName);

        // A missing tag reads as an empty one, and an empty one releases nothing, with no error: the versioning pull request is built while the release
        // candidate is still running and finds no record of it, or the release finds no record of the versioning pull request. Both are stopped here.
        if (buildData.Components.Count == 0)
        {
            throw new ReleaseWorkflowException(this._buildContext.BuildType == BuildType.VersioningPullRequest
                ? $"The release candidate has not recorded what it built: the tag '{tagName}' is missing or empty. Wait for the build of {this._buildContext.PullRequest!.Source} to finish and pass, then build this pull request again."
                : $"The versioning pull request has not recorded what to release: the tag '{tagName}' is missing or empty. Build the pull request from the release branch into {this._buildContext.BaseBranch} and wait for it to pass.");
        }

        // parse the json and map onto base versions only updating things that have actually changed - the
        // tag was written by an RC build, so its versions still carry the RC's prerelease suffix, which
        // needs stripping here so the versioning PR (and the release it feeds) land on the real version
        var finalVersions = baseVersions
            .Join(buildData
                .Components
                .Select(k => new { ItemFolder = this._environment.RootDirectory / k.RelativePath, Version = Version.Parse(k.Version) }), b => b.ItemFolder, v => v.ItemFolder, (b, v) =>
            {
                var version = new VersionSet
                {
                    Original = b.Version.VersionAtBuildTime,
                    Updated = b.Version.VersionAtBuildTime == v.Version ? null : v.Version
                };

                return b.UpdateVersion(version);
            })
            .ToImmutableArray();

        if (buildData.Releases != null)
        {
            Log.Information("Updated {totalReleases} octopus releases from tag information", buildData.Releases.Count);
            this._buildContext.SetOctopusReleaseSummaries(buildData.Releases);
        }

        return finalVersions;
    }

    private ImmutableArray<VersionedBuildItem> VersionsFromChanges(HashSet<VersionedBuildItem> baseVersions, ChangeSummary changeSummary)
    {
        // directories with changes, already calculated once build type/base branch were known
        var changedComponentDirs = changeSummary.ChangedBuildFiles
            .Select(f => f.FindBuildComponentFromFileChange(this._fileSystem, this._environment.RootDirectory))
            .OfType<AbsolutePath>()
            .Distinct()
            .ToHashSet();

        // intersect known component directories with directory paths found from git changes
        // keep any component dirs that have changes somewhere under them
        // get the component instances for those dirs from the component system or bump everything if it's a major change
        var componentsChanged = baseVersions
            .Where(c => changedComponentDirs.Any(cd =>
                ((string)cd.Parent).StartsWith(c.ItemFolder, StringComparison.OrdinalIgnoreCase)) || this._buildContext.BuildVersion.Diff == VersionBump.Major)
            .Concat(baseVersions.Where(b => b.Version.Original == Version.Empty))
            // exclude when it contains any IUnversioned items.
            .Where(i => !i.HasAction<IUnversioned>())
            .ToHashSet();

        var context = new BuildVersioningContext(componentsChanged, baseVersions, changeSummary.ChangedBuildFiles);

        foreach (var buildComponent in this._componentRegistry.Components<IVersionActions>())
        {
            buildComponent.ApplyVersioning(context);
        }

        // 2 passes allows the first run to trigger cascading changes in other types of artifact
        foreach (var buildComponent in this._componentRegistry.Components<IVersionActions>())
        {
            buildComponent.ApplyVersioning(context, true);
        }

        IComponentVersioning versioning;
        if (this._buildContext.StaticVersioning)
        {
            versioning = new StaticVersioning(context.Changes, this._buildContext.BuildVersion);
            Log.Debug("Applying static versioning to all build items");
        }
        else
        {
            Log.Debug("Applying dynamic versioning to all build items");
            versioning = new ComponentVersioning(context.Changes, this._buildContext.BuildVersion);
        }

        // apply versioning
        return versioning.ApplyVersions(baseVersions);
    }

    private void LogVersions(ImmutableArray<VersionedBuildItem> finalVersions)
    {
        foreach (var item in finalVersions)
        {
            var artifacts = item.ExtractActions<IBuildArtifact>();
            var relativeFolder = this._environment.RootDirectory.GetRelativePathTo(item.ItemFolder);
            if (item.Version.HasChanged)
            {
                Log.Information("Build Item Version: {file} @ {version} => {newVersion}", relativeFolder, item.Version.Original, item.Version.VersionAtBuildTime);
            }
            else
            {
                Log.Information("Build Item Version: {file} @ {version}", relativeFolder, item.Version.Original);
            }

            foreach (var artifact in artifacts)
            {
                Log.Information("\t Artifact: {artifactType} [{artifactName}]", artifact.Type, artifact.NativeName);
            }
        }
    }

    private async Task PrepareReleaseNotesAsync(ImmutableArray<VersionedBuildItem> buildItems, ChangeSummary changeSummary)
    {
        var components = buildItems.ToComponentVersions(this._buildContext.BuildType);

        // notes text - one entry per referenced issue with a "## Release Notes" section
        IReadOnlyCollection<ReleaseNote> notes = [];

        if (changeSummary.ReferencedIssues.Count > 0)
        {
            switch (this._environment.Ci)
            {
                case AzureCiHost:
                    // TODO(#7): gather release notes for referenced issues from Azure DevOps work items too
                    break;
                case GitHubCiHost githubActions:
                    notes = await this._githubClient.GetReleaseNotesAsync(githubActions.Repository, changeSummary.ReferencedIssues, githubActions.Token).ConfigureAwait(false);
                    break;
            }
        }

        var summary = new ReleaseNotesSummary
        {
            Components = components,
            Notes = notes,
        };

        // kept in-memory on the context for consumers, and mirrored to disk for inspection
        var releaseNotesFile = this.WriteReleaseNotes(summary);
        this._buildContext.SetReleaseNotes(summary);
        Log.Information("Prepared release notes ({noteCount} issues, {changedCount} changed / {unchangedCount} unchanged components), written to {file}",
            notes.Count, components.Count(c => c.HasChanged), components.Count(c => !c.HasChanged), releaseNotesFile);

        // a hotfix branch is only ever meant to be short-lived - merging a regular major/minor
        // release while one is still open would leave it stranded against a stale base once the
        // primary release-x.x.x branch gets swapped/deleted, so block until it's closed first.
        // doesn't apply when this PR *is* the hotfix's own versioning PR.
        if (this._buildContext.IsBuildType(BuildType.VersioningPullRequest))
        {
            var hotfixVersion = this._buildContext.BuildVersion.Original.ApplyBump(VersionBump.Patch);
            var hotfixBranch = $"release-{hotfixVersion.Major}.{hotfixVersion.Minor}.{hotfixVersion.Patch}";

            var versioningPullRequest = this._buildContext.PullRequest ?? throw new InvalidOperationException("A versioning pull request build has no pull request");
            if (!string.Equals(versioningPullRequest.Source, hotfixBranch, StringComparison.OrdinalIgnoreCase))
            {
                var hotfixOpen = this._gitClient.GetRemoteBranches(hotfixBranch).Count != 0;

                if (hotfixOpen)
                {
                    throw new ReleaseWorkflowException($"Cannot merge this release while hotfix branch {hotfixBranch} is still open. Close it (merge or delete) before merging this release.");
                }
            }
        }
    }

    private async Task<ImmutableArray<BuildItem>> CreateIntermediateItemsAsync()
    {
        Log.Debug(
            "We have found {parsedCount} valid meta files and {failedCount} invalid meta files",
            this._buildContext.ParsedMetaFiles.Count,
            this._buildContext.FailedMetaFiles.Count
        );

        if (this._buildContext.FailedMetaFiles.Count > 0)
        {
            foreach (var failed in this._buildContext.FailedMetaFiles)
            {
                Log.Warning("Meta file failed to parse {file}: {error}", failed.Path, failed.Message);
            }

            throw new BuildConfigurationException("Some meta files failed to parse, build cannot continue. Review the build log and address meta file issues.");
        }

        if (this._buildContext.ParsedMetaFiles.Count == 0)
        {
            throw new BuildConfigurationException("No meta files parsed, unable to discover build actions");
        }

        return await this._buildContext.ParsedMetaFiles.CreateBuildItemsAsync(this._componentRegistry).ConfigureAwait(false);
    }

    private async Task<ChangeSummary> GetChangeSummaryAsync()
    {
        Log.Debug("Calculating change summary for build.");

        // a PR doesn't necessarily target main/master (e.g. feature -> release-*), so diff
        // against its real target when there is one. origin/{baseBranch} is always fetched
        // above regardless, since tag lookups (vnext, component-versions, latest release) live on main.
        var compareBranch = this._buildContext.PullRequest?.Target ?? this._buildContext.BaseBranch;
        if (!string.Equals(compareBranch, this._buildContext.BaseBranch, StringComparison.OrdinalIgnoreCase))
        {
            this._gitClient.Fetch(compareBranch);
        }

        var changeSummary = BuildFunctions.GetChangeSummary(this._gitClient, this._environment.RootDirectory, compareBranch, this._buildContext.BuildType, this._buildContext.BuildVersion.Original);

        // issues can also be referenced in the PR's own title/body, or formally linked (e.g. "Fixes #123")
        // without appearing in any commit message at all - only discoverable via the host's API.
        switch (this._environment.Ci)
        {
            case AzureCiHost { PullRequestId: not null } azurePipelines:
                {
                    // TODO(#8): fetch PR title/description/linked work items for Azure DevOps PRs too
                    break;
                }
            case GitHubCiHost { IsPullRequest: true, PullRequestNumber: { } pullRequestNumber } githubActions:
                {
                    var prReferencedIssues = await this._githubClient.GetPrReferencedIssuesAsync(githubActions.Repository, pullRequestNumber, githubActions.Token).ConfigureAwait(false);
                    changeSummary = new ChangeSummary
                    {
                        ChangedBuildFiles = changeSummary.ChangedBuildFiles,
                        ReferencedIssues = changeSummary.ReferencedIssues.Union(prReferencedIssues, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal),
                    };
                    break;
                }
        }

        // counts only: a large change would otherwise list every path
        var changedFiles = changeSummary.ChangedBuildFiles;
        var changedComponentCount = changedFiles
            .Select(f => f.FindBuildComponentFromFileChange(this._fileSystem, this._environment.RootDirectory))
            .OfType<AbsolutePath>()
            .Distinct()
            .Count();
        Log.Debug("Found {fileCount} changed files, in {componentCount} build components", changedFiles.Count, changedComponentCount);

        Log.Debug("Referenced issues: {issues}", string.Join(", ", changeSummary.ReferencedIssues.Select(i => $"#{i}")));
        return changeSummary;
    }

    // a missing tag reads as an empty document, same as an annotated tag with no content
    private BuildTagData ReadTagData(string tag) => (this._gitClient.GetTagMessage(tag) ?? "{}").GetJson<BuildTagData>();

    // written once here so any later step (PR comment, Octopus release notes, GitHub Release) can
    // load the same data independently, without recomputing or re-fetching anything.
    private AbsolutePath WriteReleaseNotes(ReleaseNotesSummary summary)
    {
        var file = this._buildContext.TempDir / "release-notes.json";
        this._fileSystem.File.WriteAllText(file, summary.ToJson());
        return file;
    }
}
