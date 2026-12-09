using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Abstractions;
using System.Text.RegularExpressions;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.Utilities;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.Extension;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Internal.Github;
using Nuke.Playbook.Internal.Github.Content;
using Nuke.Playbook.Internal.Models;
using Nuke.Playbook.Internal.Retry;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Scanning;
using Nuke.Playbook.Versioning;
using Octokit;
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
    private readonly IRetryPolicy _retry;

    // release-X.Y.Z with a patch number above 0
    // the pull request label that versions every component
    internal const string VersionEverythingLabel = "version:all";

    private static readonly Regex _hotfixBranchPattern = new(@"^release-\d+\.\d+\.[1-9]\d*$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public CoreService(IBuildEnvironment environment, IBuildContextMutator buildContext, IBuildComponentRegistry componentRegistry, IFileRegistry fileRegistry, IGitClient gitClient, IFileSystem fileSystem, IGithubClient githubClient, IRetryPolicy retry)
    {
        this._environment = environment;
        this._buildContext = buildContext;
        this._componentRegistry = componentRegistry;
        this._fileRegistry = fileRegistry;
        this._gitClient = gitClient;
        this._fileSystem = fileSystem;
        this._githubClient = githubClient;
        this._retry = retry;
    }

    public async Task ReleaseMajorAsync()
    {
        var majorVersion = this._buildContext.BuildVersion.VersionAtBuildTime;

        // A major release is cut from the one release branch under development, which has a patch number of 0. A branch with a patch number above 0 is a hotfix in
        // progress: it is finished and released first, so that nothing in it is left behind. Releasing anything leaves exactly one release branch (the
        // branch-swap-and-delete dance CoreWorkflowTasks does after every release).
        var releaseBranches = this._gitClient.GetRemoteBranches("release-*").ToArray();
        var hotfixBranches = releaseBranches.Where(b => _hotfixBranchPattern.IsMatch(b)).ToArray();
        if (hotfixBranches.Length > 0)
        {
            throw new ReleaseWorkflowException(
                $"A hotfix is open ({string.Join(", ", hotfixBranches)}). Finish and release it before cutting a major release, so that nothing in it is left out of the new branch.");
        }

        var nextReleaseBranch = $"release-{majorVersion.Major}.{majorVersion.Minor}.{majorVersion.Patch}";
        var cutAlready = releaseBranches.Contains(nextReleaseBranch, StringComparer.OrdinalIgnoreCase);
        if (cutAlready && releaseBranches.Length == 1)
        {
            Log.Warning("Major release already exists: {existingRelease}, nothing to do", nextReleaseBranch);
            return;
        }

        // two branches are what a major release that failed part of the way leaves: the new one is cut, and the old one is not yet gone
        var expected = cutAlready ? 2 : 1;
        Assert.True(releaseBranches.Length == expected,
            $"Expected {(cutAlready ? $"{nextReleaseBranch} and the release branch it was cut from" : "exactly one release-x.x.x branch")}, found {releaseBranches.Length}: {string.Join(", ", releaseBranches)}");
        var currentReleaseBranch = releaseBranches.First(b => !string.Equals(b, nextReleaseBranch, StringComparison.OrdinalIgnoreCase));

        if (cutAlready)
        {
            Log.Information("{next} is cut already, so the major release carries on from {current}", nextReleaseBranch, currentReleaseBranch);
        }
        else
        {
            // the new branch is cut from the release branch, so it has to have everything that has been released: a hotfix on the base branch that is not in it would be lost
            this.EnsureTheReleaseBranchHasTheBaseBranch(currentReleaseBranch, this._buildContext.BaseBranch, "run the major release again");

            Log.Information("Cutting major release branch {branch} from {current}", nextReleaseBranch, currentReleaseBranch);
            await this.StepAsync($"Cut {nextReleaseBranch}", () => this._gitClient.Push($"origin/{currentReleaseBranch}:refs/heads/{nextReleaseBranch}")).ConfigureAwait(false);
        }

        switch (this._environment.Ci)
        {
            case GitHubCiHost githubActions:
                await this.StepAsync($"Make {nextReleaseBranch} the default branch", () => this.EnsureDefaultBranchAsync(githubActions.Repository, nextReleaseBranch)).ConfigureAwait(false);
                await this.StepAsync("Retarget the open pull requests", () => this.RetargetOpenPullRequestsAsync(githubActions.Repository, currentReleaseBranch, nextReleaseBranch)).ConfigureAwait(false);
                await this.StepAsync($"Delete the superseded release branch {currentReleaseBranch}", () => this._gitClient.DeleteRemoteRef(currentReleaseBranch)).ConfigureAwait(false);
                break;
            case AzureCiHost:
                // TODO(#5): default branch swap not supported for Azure DevOps repos yet
                break;
        }
    }

    private async Task EnsureDefaultBranchAsync(string repository, string branch)
    {
        var defaultBranch = await this._githubClient.GetDefaultBranchAsync(repository, this._environment.RepoToken).ConfigureAwait(false);
        if (string.Equals(defaultBranch, branch, StringComparison.OrdinalIgnoreCase))
        {
            Log.Debug("{branch} is already the default branch", branch);
            return;
        }

        Log.Debug("Setting {branch} as the default branch", branch);
        await this._githubClient.SetDefaultBranchAsync(repository, branch, this._environment.RepoToken).ConfigureAwait(false);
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
                        this._buildContext.BuildType,
                        this._buildContext.ImageScans);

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
        await this.PostImageScanChecksAsync().ConfigureAwait(false);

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
            ImageScans = this._buildContext.ImageScans.Count == 0 ? null : this._buildContext.ImageScans.Select(s => s.ForRecord()).ToArray(),
            SbomPackageVersion = this.SbomPackageVersionToRecord(),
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

    // the link of the build is to its job, and a run's artifacts are listed on the page of the run
    private static string RunPage(string runLink) => Regex.Replace(runLink, @"/job/\d+/?$", string.Empty, RegexOptions.None, TimeSpan.FromSeconds(1));

    // What the image scanners found is listed in a check for each image, on the commit the build is of: the pull request's head, or the commit of a candidate. The
    // list is not in the pull request comment, which has a size limit. The comment and the tag the versioning pull request reads link to the checks instead. A token that
    // may not write checks does not fail the build: it is a report.
    private async Task PostImageScanChecksAsync()
    {
        var scans = this._buildContext.ImageScans;
        if (scans.Count == 0 || this._environment.Ci is not GitHubCiHost github || !this._buildContext.IsBuildType(BuildType.PullRequest, BuildType.ReleaseCandidate))
        {
            return;
        }

        var scanFolder = ScanFiles.Directory(this._buildContext.TempDir);
        var reportLink = this._fileSystem.Directory.Exists(scanFolder) && this._fileSystem.Directory.EnumerateFiles(scanFolder).Any() ? $"{RunPage(github.RunLink)}#artifacts" : null;
        var linked = new List<ImageScanSummary>();
        try
        {
            var commit = this._buildContext.PullRequest is { } pullRequest
                ? await this._githubClient.GetPullRequestHeadCommitAsync(github.Repository, int.Parse(pullRequest.PrId, CultureInfo.InvariantCulture), github.Token).ConfigureAwait(false)
                : this._buildContext.GitRepository.Commit ?? throw new ReleaseWorkflowException("The commit this build is of is not known, so its image scan checks cannot be made");
            foreach (var scan in scans)
            {
                var check = scan.ToCheck();
                var link = await this._githubClient.CreateCheckRunAsync(github.Repository, commit, check.Name, check.Title, check.Summary, check.Text, check.Conclusion, github.Token).ConfigureAwait(false);
                linked.Add(scan with { DetailsLink = link, ReportLink = reportLink });
            }
        }
        catch (ApiException exception)
        {
            Log.Warning("The image scan checks could not be made ({message}): the workflow's token needs to be allowed to write checks (permissions: checks: write)", exception.Message);
            linked.AddRange(scans.Skip(linked.Count).Select(scan => scan with { ReportLink = reportLink }));
        }

        this._buildContext.SetImageScans(linked);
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

    // A release candidate makes the SBOM package at its own build version, and records that version once the package is pushed (whatever pushed it says so). The
    // versioning pull request reads it from the candidate's tag and records it again in vnext, which the release reads: a version means the package is promoted,
    // none means the release makes the bills itself. The release records nothing, as its package is promoted by then.
    private string? SbomPackageVersionToRecord() => this._buildContext.BuildType switch
    {
        BuildType.ReleaseCandidate or BuildType.VersioningPullRequest => this._buildContext.SbomPackageVersion,
        _ => null,
    };

    // remove octopus info for releases
    private static BuildTagData WithoutOctopusInfo(BuildTagData buildData) =>
        new()
        {
            Components = buildData.Components,
            SbomPackageVersion = buildData.SbomPackageVersion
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

    // Every step looks at what is there before it changes anything, so a release that failed part of the way is run again by running it again: a step that is
    // done says so and moves on. The vnext tag is the record that a release is under way, and is the last thing to go; the GitHub release is a draft until the
    // end, so a failure never leaves a published release (a name that can be reserved for ever) that the rest of the release did not reach.
    private async Task ReleaseAsync(BuildTagData buildData, ReleaseNotesSummary releaseNotes)
    {
        Log.Information("Release build detected, running versioning actions");
        var version = this._buildContext.BuildVersion.VersionAtBuildTime.ToString();
        var markdown = releaseNotes.ToMarkdown(includeArtifacts: true);
        await this.StepAsync("Update the component versions tag", () =>
        {
            this._gitClient.CreateTag("component-versions", buildData.ToJson());
            this._gitClient.Push("component-versions", force: true);
        }).ConfigureAwait(false);

        await this.StepAsync($"Tag the release {version}", () => this.EnsureReleaseTag(version, markdown)).ConfigureAwait(false);
        await this.StepAsync($"Remove the candidate tag {version}-components", () => this._gitClient.DeleteRemoteRef($"{version}-components")).ConfigureAwait(false);

        // the tag alone doesn't surface in the Releases tab - create the host's release object too
        switch (this._environment.Ci)
        {
            case GitHubCiHost githubActions:
                await this.StepAsync($"Create the GitHub release {version}", () => this._githubClient.EnsureDraftReleaseAsync(githubActions.Repository, version, version, this.ReleaseBody(markdown), githubActions.Token)).ConfigureAwait(false);
                await this.AttachReleaseAssetsAsync(githubActions, version).ConfigureAwait(false);
                await this.HandOverToNextReleaseBranchAsync(githubActions.Repository).ConfigureAwait(false);

                // a hotfix is released beside the release under development, which was cut before it: the fix has to reach that branch too
                if (this._buildContext.BuildVersion.VersionAtBuildTime.Patch != 0)
                {
                    await this.MergeHotfixIntoOpenReleasesAsync(githubActions).ConfigureAwait(false);
                }

                await this.StepAsync($"Publish the GitHub release {version}", () => this._githubClient.PublishReleaseAsync(githubActions.Repository, version, githubActions.Token)).ConfigureAwait(false);
                break;
            case AzureCiHost:
                // TODO(#6): create an Azure DevOps release with the notes attached
                break;
        }

        await this.StepAsync("Remove the vnext tag, ready for the next release", () => this._gitClient.DeleteRemoteRef($"vnext-{version}")).ConfigureAwait(false);
    }

    // The GitHub release says what the image scanners found in every image the release ships (the counts; the full reports are its assets). The tag keeps the
    // release notes only: a scan is of a day, and the tag is of the code.
    private string ReleaseBody(string releaseNotes)
    {
        var scans = this._buildContext.ImageScans.ToMarkdown("Image Scanning");
        return string.IsNullOrEmpty(scans) ? releaseNotes : $"{releaseNotes}\n\n{scans}\n\nThe scanners' full reports are attached to this release.";
    }

    // Every software bill of materials the build has by now (taken out of the promoted package, or made by the release) and every scanner's report is attached to
    // the release while it is still a draft: a published release can be immutable, and then nothing can be added to it.
    private async Task AttachReleaseAssetsAsync(GitHubCiHost github, string version)
    {
        var tempDir = this._buildContext.TempDir;
        var folders = new[]
        {
            (SbomFiles.Directory(tempDir, SbomKind.DotNet), SbomFiles.Pattern),
            (SbomFiles.Directory(tempDir, SbomKind.Docker), SbomFiles.Pattern),
            (ScanFiles.Directory(tempDir), "*.json"),
        };
        foreach (var (directory, pattern) in folders)
        {
            if (!this._fileSystem.Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in this._fileSystem.Directory.GetFiles(directory, pattern).Order(StringComparer.Ordinal))
            {
                var name = this._fileSystem.Path.GetFileName(file);
                await this.StepAsync($"Attach {name} to the GitHub release {version}", async () =>
                {
                    var stream = this._fileSystem.File.OpenRead(file);
                    await using (stream.ConfigureAwait(false))
                    {
                        await this._githubClient.EnsureReleaseAssetAsync(github.Repository, version, name, stream, github.Token).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);
            }
        }
    }

    // A tag is never moved: one on origin that is on this commit is the work of an earlier run of this release, and one on another commit is not ours to touch.
    private void EnsureReleaseTag(string version, string markdown)
    {
        var commit = this._gitClient.GetCurrentCommit();
        var existing = this._gitClient.GetRemoteTagTarget(version);
        if (existing == null)
        {
            Log.Debug("Creating release tag {tag} @ {commit}", version, commit);
            this._gitClient.CreateTag(version, markdown);
            this._gitClient.Push(version);
            return;
        }

        if (!string.Equals(existing, commit, StringComparison.OrdinalIgnoreCase))
        {
            throw new ReleaseWorkflowException($"The tag {version} is on origin at {existing}, not at this commit ({commit}). A tag is never moved, so the release cannot be finished here: find out what made it.");
        }

        Log.Information("Release tag {tag} is already on origin at this commit", version);
    }

    // runs one step of the release, again when it failed for a reason that passes (GitHub or the network being briefly unavailable)
    private Task StepAsync(string description, Action step) =>
        this._retry.RunAsync(description, () =>
        {
            step();
            return Task.CompletedTask;
        });

    private Task StepAsync(string description, Func<Task> step) => this._retry.RunAsync(description, step);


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

        await this.StepAsync($"Cut the next release branch {nextReleaseBranch}", () =>
        {
            if (this._gitClient.GetRemoteBranches(nextReleaseBranch).Count != 0)
            {
                Log.Debug("Next release branch {branch} already exists, not creating it", nextReleaseBranch);
                return;
            }

            Log.Information("Creating next release branch {branch}", nextReleaseBranch);
            this._gitClient.Push($"HEAD:refs/heads/{nextReleaseBranch}");
        }).ConfigureAwait(false);

        await this.StepAsync($"Make {nextReleaseBranch} the default branch", () => this.EnsureDefaultBranchAsync(repository, nextReleaseBranch)).ConfigureAwait(false);

        // a hotfix is released beside the release under development, which stays as it is: nothing is based on the hotfix branch that should move onto it
        if (releaseVersion.Patch == 0)
        {
            await this.StepAsync("Retarget the open pull requests", () => this.RetargetOpenPullRequestsAsync(repository, mergedReleaseBranch, nextReleaseBranch)).ConfigureAwait(false);
        }

        await this.StepAsync($"Delete the merged release branch {mergedReleaseBranch}", () => this._gitClient.DeleteRemoteRef(mergedReleaseBranch)).ConfigureAwait(false);
    }

    // A hotfix lands on main, and the release under development was cut before it. Main is merged into that branch, by GitHub, with the bot's token (the
    // ruleset lets the bot past its pull request rule). When they conflict, a branch of main is pushed and a pull request is opened for a person to resolve, with
    // a first approval from Actions: the ruleset wants two reviews, and the bot that opens the request cannot approve its own.
    private async Task MergeHotfixIntoOpenReleasesAsync(GitHubCiHost github)
    {
        var version = this._buildContext.BuildVersion.VersionAtBuildTime;
        var hotfixBranch = $"release-{version.Major}.{version.Minor}.{version.Patch}";
        var openReleases = this._gitClient.GetRemoteBranches("release-*").Where(b => !string.Equals(b, hotfixBranch, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (openReleases.Length == 0)
        {
            Log.Warning("Hotfix {version} has no open release branch to merge into", version);
            return;
        }

        foreach (var release in openReleases)
        {
            await this.MergeHotfixIntoReleaseAsync(github, version.ToString(), release).ConfigureAwait(false);
        }
    }

    private async Task MergeHotfixIntoReleaseAsync(GitHubCiHost github, string version, string release)
    {
        var source = this._buildContext.BaseBranch;
        // the commit message of the merge, and the title of the pull request when they conflict: it stays in the graph, so it says what made it and why
        var title = $"Automated: sync hotfix {version} to current release";
        var outcome = await this._retry.RunAsync($"Merge the hotfix into {release}", () => this._githubClient.MergeBranchAsync(github.Repository, release, source, title, this._environment.RepoToken)).ConfigureAwait(false);

        switch (outcome)
        {
            case MergeOutcome.Merged:
                Log.Information("Merged hotfix {version} into {release}", version, release);
                break;
            case MergeOutcome.AlreadyUpToDate:
                Log.Information("{release} already has hotfix {version}", release, version);
                break;
            case MergeOutcome.Conflict:
                await this.StepAsync($"Open the pull request that merges the hotfix into {release}", () => this.OpenHotfixPullRequestAsync(github, version, release, source, title)).ConfigureAwait(false);
                break;
        }
    }

    private async Task OpenHotfixPullRequestAsync(GitHubCiHost github, string version, string release, string source, string title)
    {
        var branch = $"hotfix-merge/{version}-into-{release}";
        var body = PrCommentExtensions.ToHotfixMergeComment<GithubContent>(version, release, source, branch, this._buildContext.Tone);

        await this._githubClient.CreateBranchAsync(github.Repository, branch, source, this._environment.RepoToken).ConfigureAwait(false);
        var token = this._environment.RepoToken;
        var number = await this._githubClient.FindOpenPullRequestAsync(github.Repository, branch, release, token).ConfigureAwait(false)
            ?? await this._githubClient.CreatePullRequestAsync(github.Repository, branch, release, title, body, token).ConfigureAwait(false);
        Log.Warning("Hotfix {version} conflicts with {release}: opened pull request {number} to resolve it", version, release, number);

        try
        {
            await this._githubClient.ApprovePullRequestAsync(github.Repository, number, github.Token).ConfigureAwait(false);
        }
        catch (ApiException exception)
        {
            Log.Warning("Could not approve pull request {number}: {reason}. The repository must allow GitHub Actions to approve pull requests", number, exception.Message);
        }
    }

    // The release branch a pull request was based on is about to be deleted. GitHub does not move the requests off it, and a request left on a deleted base
    // cannot merge, so each is retargeted and its comment is replaced with one saying so: its branch has to take the new release branch before it can merge,
    // as branches must be up to date with their target.
    private async Task RetargetOpenPullRequestsAsync(string repository, string fromBranch, string toBranch)
    {
        var token = this._environment.RepoToken;
        var pullRequests = await this._githubClient.GetOpenPullRequestNumbersAsync(repository, fromBranch, token).ConfigureAwait(false);

        Log.Debug("Retargeting {count} open pull requests from {old} to {new}", pullRequests.Count, fromBranch, toBranch);
        await this._githubClient.RetargetOpenPullRequestsAsync(repository, fromBranch, toBranch, token).ConfigureAwait(false);

        var comment = PrCommentExtensions.ToRetargetedComment<GithubContent>(fromBranch, toBranch, this._buildContext.Tone);
        foreach (var pullRequest in pullRequests)
        {
            await this._githubClient.UpsertPrCommentAsync(repository, pullRequest, comment, token).ConfigureAwait(false);
        }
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

    // Releases and hotfixes are the only things that reach the base branch, so the release branch has everything on it unless a hotfix was released after the
    // release branch was cut and has not been merged in. Merging the release would then undo the hotfix, or conflict with it. A branch ruleset with "require
    // branches to be up to date" says the same, but not everyone has one, and its message is no help.
    private void EnsureTheReleaseBranchHasTheBaseBranch(string release, string target, string thenDo)
    {
        this._gitClient.Fetch(target);
        this._gitClient.Fetch(release);

        switch (this._gitClient.IsAncestor($"origin/{target}", $"origin/{release}"))
        {
            case false:
                throw new ReleaseWorkflowException(
                    $"{release} does not have everything that is on {target}: most likely a hotfix was released after {release} was cut and has not been merged into it. "
                    + $"Ask a repo or org owner (one on the bypass list of the ruleset that protects release branches) to make sure {release} is up to date. "
                    + $"Merge {target} into {release} (when a hotfix conflicts, a pull request has been opened for it, with the steps), then {thenDo}.");
            case null:
                throw new ReleaseWorkflowException(
                    $"Git could not compare {release} with {target}, so whether {release} has everything that is on {target} is not known. "
                    + $"Check that both branches are fetched in full (the checkout needs the whole history), then {thenDo}.");
        }
    }

    private ImmutableArray<VersionedBuildItem> VersionsFromTag(HashSet<VersionedBuildItem> baseVersions)
    {
        if (this._buildContext.BuildType == BuildType.VersioningPullRequest)
        {
            var pullRequest = this._buildContext.PullRequest!;
            this.EnsureTheReleaseBranchHasTheBaseBranch(pullRequest.Source, pullRequest.Target, "build this pull request again");
        }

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

        this._buildContext.SetSbomPackageVersion(buildData.SbomPackageVersion);

        if (buildData.ImageScans != null)
        {
            Log.Information("Read the image scans of {images} images from tag information", buildData.ImageScans.Count);
            this._buildContext.SetImageScans(buildData.ImageScans);
        }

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
        // get the component instances for those dirs from the component system or bump everything if it's a major change or the version:all label is on
        var componentsChanged = baseVersions
            .Where(c => changedComponentDirs.Any(cd =>
                ((string)cd.Parent).StartsWith(c.ItemFolder, StringComparison.OrdinalIgnoreCase)) || this._buildContext.BuildVersion.Diff == VersionBump.Major || changeSummary.VersionEverything)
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

    // A label on a pull request says every component is versioned, whatever git says changed: a hotfix is released with all its packages new, say. A pull request
    // build reads its own labels. The release candidate is built after the merge, from a push with no pull request, so it reads the labels of the issues and
    // pull requests its commits name (a squash merge names its pull request), which is every one merged into the release branch since the last release.
    private async Task<bool> LabelsVersionEverythingAsync(ChangeSummary changeSummary)
    {
        if (this._buildContext.PullRequest is { } pullRequest)
        {
            return pullRequest.Labels.Contains(VersionEverythingLabel, StringComparer.OrdinalIgnoreCase);
        }

        if (this._environment.Ci is GitHubCiHost github && this._buildContext.IsBuildType(BuildType.ReleaseCandidate) && changeSummary.ReferencedIssues.Count > 0)
        {
            var labels = await this._githubClient.GetIssueLabelsAsync(github.Repository, changeSummary.ReferencedIssues, github.Token).ConfigureAwait(false);
            return labels.Contains(VersionEverythingLabel);
        }

        return false;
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

                    // the pull request is an issue to GitHub, so its own body is read for a "## Release Notes" section like any referenced issue: a change that has no ticket
                    // can say what it did in its description. (Once merged, the squashed commit names the pull request, so the notes carry on into the release.)
                    prReferencedIssues = new HashSet<string>(prReferencedIssues, StringComparer.Ordinal) { pullRequestNumber.ToString(CultureInfo.InvariantCulture) };
                    changeSummary = new ChangeSummary
                    {
                        ChangedBuildFiles = changeSummary.ChangedBuildFiles,
                        ReferencedIssues = changeSummary.ReferencedIssues.Union(prReferencedIssues, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal),
                    };
                    break;
                }
        }

        if (await this.LabelsVersionEverythingAsync(changeSummary).ConfigureAwait(false))
        {
            Log.Information("Versioning every component: the {label} label is on the pull request, or on one that was merged into this branch", VersionEverythingLabel);
            changeSummary = changeSummary with { VersionEverything = true };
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
