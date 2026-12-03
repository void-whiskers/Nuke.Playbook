using System.Globalization;
using System.IO.Abstractions;
using Nuke.Common;
using Nuke.Common.Git;
using Nuke.Common.Utilities;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Cli.Internal;
using Nuke.Playbook.Context;
using Nuke.Playbook.Extension;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Internal.Github.Content;
using Nuke.Playbook.Internal.Retry;
using Nuke.Playbook.Meta.Internal;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Versioning;
using Serilog;
using SimpleInjector;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Internal;

/// <summary>
/// Backs IBase.CoreBoot - not a DI service, deliberately. Everything here is single-call-site,
/// boot-time orchestration (git/GitHub calls, then a couple of registrations) with no reason to be
/// resolved from anywhere else, so it's a plain static method taking exactly what it needs (the
/// build instance for [Parameter]-bound values, the container to register into) rather than a
/// constructor-injected class.
/// </summary>
internal static class CoreBootLogic
{
    public static async Task RunAsync(IBase build)
    {
        IBase.CreateContainer();
        var container = IBase.Container;

        // registered before the plugins so the end-to-end harness (or a plugin) can replace it - everything
        // below reads the build through it, resolved once the plugins have run
        container.RegisterInstance<IBuildEnvironment>(new BuildEnvironment(build, IBase.PluginContext.RootDirectory));

        RegisterCoreServices(container);
        RunPlugins(build, container);

        // every registration is in. Verify is the first thing to touch the container (it builds every
        // registration, which also locks it), so a broken or missing registration - a plugin override
        // included - fails here, before any git/GitHub work, rather than at some later resolve.
        container.Verify();

        var environment = container.GetInstance<IBuildEnvironment>();
        var gitClient = container.GetInstance<IGitClient>();
        var githubClient = container.GetInstance<IGithubClient>();
        var buildContext = container.GetInstance<IBuildContextMutator>();

        Log.Debug("Setting up the build, gathering repository info");

        if (environment.IsServerBuild)
        {
            ConfigureGitIdentity(gitClient);
        }

        var baseBranch = buildContext.BaseBranch;
        gitClient.Fetch(baseBranch);
        var releaseInProgress = ReleaseInProgress(gitClient, environment.Repository.IsOnMainOrMasterBranch());
        var latestReleasedVersion = LatestReleasedVersion(gitClient, baseBranch, releaseInProgress);

        var (buildNumberData, pullRequest) = await WorkOutBuildNumberAsync(environment, gitClient, githubClient, latestReleasedVersion, releaseInProgress, baseBranch).ConfigureAwait(false);

        var set = new VersionSet
        {
            Original = latestReleasedVersion,
            Updated = latestReleasedVersion.ApplyBump(buildNumberData.Bump).Change(
                build: buildNumberData.BuildNumber,
                prerelease: buildNumberData.PreRelease),
        };

        buildContext.SetBuildVersion(set, buildNumberData.BuildType);
        if (pullRequest != null)
        {
            buildContext.SetPrInfo(pullRequest);
            await PostBuildStartedCommentAsync(environment, githubClient, buildContext, pullRequest).ConfigureAwait(false);
        }

        // the release branch workflows only need the version bump worked out above, not the build itself -
        // and run from a checkout that may have nothing to build
        if (environment.IsReleaseMajorScheduled || environment.IsReleaseHotFixScheduled)
        {
            return;
        }

        // the build items, change summary, component versions and release notes - every target after
        // this one reads them from the context
        await container.GetInstance<ICoreService>().PrepareBuildAsync().ConfigureAwait(false);
    }

    // local (repo-scoped) config only - annotated tags/commits made by this build should
    // be attributed to the bot, not whichever human happened to trigger the run
    private static void ConfigureGitIdentity(IGitClient gitClient)
    {
        gitClient.SetConfig("user.name", "github-actions[bot]");
        gitClient.SetConfig("user.email", "41898282+github-actions[bot]@users.noreply.github.com");
    }

    // The release under way, if any: on the main branch a vnext tag names it (null elsewhere, and on main when none is).
    private static string? ReleaseInProgress(IGitClient gitClient, bool onMain) =>
        onMain
            ? gitClient.GetTagRefs("vnext-*").Select(t => t.TrimStart("refs/tags/vnext-")).SingleOrDefault()
            : null;

    // The version of the release under way is not "released" until the release has finished, even when its tag is already there (a run that failed after
    // pushing the tag): the version is taken from the one before, so a release run again is the same release, not an ordinary build.
    private static Version LatestReleasedVersion(IGitClient gitClient, string baseBranch, string? releaseInProgress) =>
        gitClient
            .GetTagsMergedInto(baseBranch)
            .Where(t => !t.Contains('-', StringComparison.Ordinal) && !string.Equals(t, releaseInProgress, StringComparison.Ordinal))
            .GetLatestVersionFromTags() ?? new Version(0);

    private static void RegisterCoreServices(Container container)
    {
        // the core services, registered by type or lazily so nothing is built yet: a plugin (or the end-to-end
        // harness's additional plugin) that registers the same type below replaces the default, along with
        // anything built on top of it. Resolved only once every plugin has run.
        container.RegisterSingleton<IGitClient>(() => new GitClient(IBase.PluginContext.RootDirectory));
        container.RegisterSingleton<IGitHubApiClientFactory, GitHubApiClientFactory>();
        container.RegisterSingleton<IGithubClient, GithubClient>();
        container.RegisterSingleton<IFileRegistry>(() => new FileRegistry(container.GetInstance<IFileSystem>()) { KeepFilesOnDisk = container.GetInstance<IBuildEnvironment>().KeepFilesOnDisk });

        // IBuildContext needs git/PR info this method gathers further down, and Initialise can't provide that, so
        // it is built here (first resolved below) rather than earlier. SetBuildVersion/SetPrInfo mutate it
        // through IBuildContextMutator - the same instance as IBuildContext.
        container.RegisterSingleton(() => new InternalBuildContext(
            IBase.PluginContext,
            IBase.Gallery,
            MetaFiles.DiscoverMetaFiles(container.GetInstance<IFileSystem>(), IBase.PluginContext.RootDirectory),
            container.GetInstance<IGitClient>()));
        container.RegisterSingleton<IBuildContext>(container.GetInstance<InternalBuildContext>);
        container.RegisterSingleton<IBuildContextMutator>(container.GetInstance<InternalBuildContext>);

        // ICoreService registers here, not in IBase.Initialise - its constructor depends on
        // IBuildContextMutator, which only exists from this point on. See IBase.Initialise's comment.
        container.RegisterInstance(TimeProvider.System);
        container.RegisterSingleton<IRetryPolicy, TransientRetryPolicy>();
        container.Register<ISbomPackages, SbomPackages>();
        container.Register<ICoreService, CoreService>();
    }

    // The hotfix and major workflows work out a version and cut a branch. No plugin builds, publishes or deploys anything in them, so the plugins the build lists
    // are not run: their settings are not checked either, and a hotfix is not stopped by an Octopus token it will never use.
    private static bool IsAVersionOnlyWorkflow(IBase build) =>
        build.ScheduledTargets.Contains(build.ReleaseMajor) || build.ScheduledTargets.Contains(build.ReleaseHotFix);

    // plugins register last of all so anything they re-register overrides the core registration - and before the slow git/GitHub work, so a plugin missing a
    // required parameter fails the build straight away. The ones added with WithAdditionalPlugin come after the generated ones, so they have the last word.
    private static void RunPlugins(IBase build, Container container)
    {
        if (!IsAVersionOnlyWorkflow(build))
        {
            RegisterPlugins(build.PluginRegistrations, container);
        }

        RegisterPlugins(IBase.AdditionalPlugins, container);
    }

    private static void RegisterPlugins(IEnumerable<PluginRegistration> registrations, Container container)
    {
        foreach (var registration in registrations)
        {
            Log.Information("Running plugin {plugin}", registration.Plugin.Name);
            registration.Register(container, IBase.PluginContext);
        }
    }

    // The version inputs for this build, and the pull request it is for (null when it isn't one): a release bump
    // target decides it outright, a pull request build is told by the CI host, anything else by the branch.
    private static async Task<(BuildNumberData BuildNumberData, PrInfo? PullRequest)> WorkOutBuildNumberAsync(
        IBuildEnvironment environment, IGitClient gitClient, IGithubClient githubClient, Version latestReleasedVersion, string? releaseInProgress, string baseBranch)
    {
        // state for build number calc
        var buildNumberData = new BuildNumberData(string.Empty, null, VersionBump.Minor, BuildType.Branch);

        PrInfo? pullRequest = null;
        if (environment.IsServerBuild)
        {
            pullRequest = await GetPullRequestAsync(environment, githubClient).ConfigureAwait(false);
            if (pullRequest != null)
            {
                buildNumberData = pullRequest.CalculateBuildVersion(buildNumberData, latestReleasedVersion, baseBranch);
            }
        }

        // if we're running the release bump target then calculate build version as major bump
        if (environment.IsReleaseMajorScheduled)
        {
            buildNumberData = buildNumberData with
            {
                BuildType = BuildType.MajorBump,
                Bump = VersionBump.Major,
            };
        }
        // if we're running the hotfix target then calculate build version as a patch bump off the
        // current released version, regardless of whatever branch/PR heuristics would otherwise apply
        else if (environment.IsReleaseHotFixScheduled)
        {
            buildNumberData = buildNumberData with
            {
                BuildType = BuildType.HotFixBump,
                Bump = VersionBump.Patch,
            };
        }
        // if it's not a pr work out based on branch name being built
        else if (pullRequest == null)
        {
            buildNumberData = await BuildNumberForBranchAsync(environment, githubClient, latestReleasedVersion, releaseInProgress, buildNumberData).ConfigureAwait(false);
        }

        return (buildNumberData, pullRequest);
    }

    // ci agnostic pr info, null when the build isn't for a pull request
    private static async Task<PrInfo?> GetPullRequestAsync(IBuildEnvironment environment, IGithubClient githubClient)
    {
        switch (environment.Ci)
        {
            case AzureCiHost { PullRequestId: not null } azurePipelines:
                // Azure DevOps PR metadata doesn't surface labels via the build-server host object
                return new PrInfo(CiHostValues.Required(azurePipelines.PullRequestSourceBranch, "the pull request source branch"),
                    CiHostValues.Required(azurePipelines.PullRequestTargetBranch, "the pull request target branch"),
                    azurePipelines.PullRequestId.GetValueOrDefault().ToString(CultureInfo.InvariantCulture),
                    azurePipelines.BuildId.ToString(CultureInfo.InvariantCulture),
                    new HashSet<string>(StringComparer.Ordinal));
            case GitHubCiHost { IsPullRequest: true } githubActions:
                var labels = await githubClient.GetPrLabelsAsync(githubActions.Repository, CiHostValues.Required(githubActions.PullRequestNumber, "the pull request number"), githubActions.Token).ConfigureAwait(false);
                var buildNumber = await githubClient.GetSequentialBuildNumberAsync(githubActions.Repository, githubActions.RunId, CiHostValues.Required(githubActions.HeadRef, "the head ref"), "pull_request", githubActions.Token).ConfigureAwait(false);
                return new PrInfo(CiHostValues.Required(githubActions.HeadRef, "the head ref"), CiHostValues.Required(githubActions.BaseRef, "the base ref"),
                    CiHostValues.Required(githubActions.PullRequestNumber, "the pull request number").ToString(CultureInfo.InvariantCulture), buildNumber,
                    labels);
            default:
                return null;
        }
    }

    private static async Task<BuildNumberData> BuildNumberForBranchAsync(
        IBuildEnvironment environment, IGithubClient githubClient, Version latestReleasedVersion, string? releaseInProgress, BuildNumberData buildNumberData)
    {
        // sequential per-branch build number for CI push builds - github.run_number is global
        // to the workflow file, so repeated pushes to different release-*/feat/ branches would
        // otherwise share one counter and repeated pushes to the *same* branch would produce
        // identical prerelease package versions. Not applied to BuildType.Release below: that
        // version becomes the actual git release tag, and a build-metadata suffix would corrupt it.
        string? pushBuildNumber = null;
        if (environment.IsServerBuild && environment.Ci is GitHubCiHost githubActions && !environment.Repository.IsOnMainOrMasterBranch())
        {
            pushBuildNumber = await githubClient.GetSequentialBuildNumberAsync(githubActions.Repository,
                githubActions.RunId, githubActions.RefName, "push", githubActions.Token).ConfigureAwait(false);
        }

        // main line, a release was merged.
        if (environment.Repository.IsOnMainOrMasterBranch())
        {
            return BuildNumberForMergedRelease(latestReleasedVersion, releaseInProgress, buildNumberData);
        }

        if (environment.Repository.Branch?.StartsWith("feat/", StringComparison.OrdinalIgnoreCase) == true)
        {
            // feature branches we take the first x chars of feature name for package names
            // keep a minor bump
            var trimmed = environment.Repository.Branch.TrimStart("feat/");
            return buildNumberData with
            {
                PreRelease = trimmed[..Math.Min(trimmed.Length, 15)],
                BuildNumber = pushBuildNumber ?? buildNumberData.BuildNumber
            };
        }

        if (environment.Repository.Branch?.StartsWith("release-", StringComparison.OrdinalIgnoreCase) == true)
        {
            return BuildNumberForReleaseBranch(environment.Repository.Branch, latestReleasedVersion, buildNumberData, pushBuildNumber);
        }

        if (environment.Repository.IsOnDevelopBranch())
        {
            // dev branch makes dev packages
            return buildNumberData with
            {
                PreRelease = "dev",
                BuildNumber = pushBuildNumber ?? buildNumberData.BuildNumber
            };
        }

        return buildNumberData with
        {
            PreRelease = "local",
            BuildNumber = "9999"
        };
    }

    private static BuildNumberData BuildNumberForMergedRelease(Version latestReleasedVersion, string? vNextTag, BuildNumberData buildNumberData)
    {
        // the vnext tag names the bump being made
        if (string.IsNullOrWhiteSpace(vNextTag) || !Version.TryParse(vNextTag, out var vnext))
        {
            Assert.Fail("Failed to parse vNext tag from refs/tags/vnext-*");
            return buildNumberData;
        }

        var diff = latestReleasedVersion | vnext;
        return diff.HasValue
            ? buildNumberData with
            {
                BuildType = BuildType.Release,
                Bump = diff.Value,
            }
            : buildNumberData;
    }

    // release branches, make rc packages
    // calculate bump from version diff
    // pr should be release -> main -- release candidates
    private static BuildNumberData BuildNumberForReleaseBranch(string branch, Version latestReleasedVersion, BuildNumberData buildNumberData, string? pushBuildNumber)
    {
        if (!Version.TryParse(branch.TrimStart("release-"), out var releaseVersion))
        {
            return buildNumberData;
        }

        var diff = latestReleasedVersion | releaseVersion;
        return diff.HasValue
            ? buildNumberData with
            {
                Bump = diff.Value,
                PreRelease = "rc",
                BuildType = BuildType.ReleaseCandidate,
                BuildNumber = pushBuildNumber ?? buildNumberData.BuildNumber
            }
            : buildNumberData;
    }

    // posted as early as possible (before any step that could fail/get superseded) so the
    // marker comment exists from the PR's very first build - CoreWorkflowTasks overwrites
    // this same comment in place once real results are ready, which doesn't move its
    // position in the thread. Without this, the comment isn't created until a build
    // actually reaches that final step, which on a PR with lots of pushes (each cancelling
    // the last, unfinished build) can end up being long after the PR opened - by then it
    // renders buried under all the intervening "pushed a commit" activity instead of near
    // the top. Needs the full computed version, not just the sequential build number, so
    // it has to wait until SetBuildVersion has actually run.
    private static async Task PostBuildStartedCommentAsync(IBuildEnvironment environment, IGithubClient githubClient, IBuildContextMutator buildContext, PrInfo pullRequest)
    {
        switch (environment.Ci)
        {
            case GitHubCiHost githubActions:
                var startedBuildNumberLink = $"[{buildContext.BuildVersion.VersionAtBuildTime}]({githubActions.RunLink})";
                var buildStartedBody = EmbeddedResources.GetResource<GithubContent>($"{buildContext.Tone}.build_started.md")
                    .Replace("{{BuildNumber}}", startedBuildNumberLink, StringComparison.Ordinal);
                await githubClient.UpsertPrCommentAsync(githubActions.Repository, int.Parse(pullRequest.PrId, CultureInfo.InvariantCulture),
                    buildStartedBody, githubActions.Token).ConfigureAwait(false);
                break;
            case AzureCiHost:
                // TODO(#9): post the equivalent "build started" placeholder comment on Azure DevOps, if/when we support it
                break;
        }
    }
}
