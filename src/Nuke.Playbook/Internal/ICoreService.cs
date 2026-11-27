namespace Nuke.Playbook.Internal;

/// <summary>
/// The business logic behind IBase's own core targets (CoreBoot, CoreWorkflowTasks, CoreCleanup, ReleaseMajor, ReleaseHotFix) - same
/// treatment every plugin already got: the target body resolves this and calls one method,
/// everything else moves here so it's unit-testable without Nuke/DI machinery. The
/// Nuke-framework members these need (CI host, repository, root directory, IsSucceeding, ...) come
/// from IBuildEnvironment, injected like any other dependency.
///
/// Every git operation goes through IGitClient and every GitHub call through IGithubClient, so
/// these are testable against FakeGitClient/a fake GitHub client - no real git repo or tags needed.
/// </summary>
internal interface ICoreService
{
    /// <summary>
    /// Discovers the build items, works out the change summary, versions the components and prepares
    /// the release notes, in that order - run once by CoreBoot after the plugins have registered.
    /// </summary>
    Task PrepareBuildAsync();

    Task RunWorkflowTasksAsync();
    Task CleanupAsync();
    Task ReleaseMajorAsync();
    void ReleaseHotFix();

    /// <summary>
    /// Computes the banner Playbook.OnBuildFinished() prints and stashes it on build.FinalMessage -
    /// wired via ExecutesFromDi&lt;ICoreService&gt; onto every top-level target (FullBuild, QuickBuild, ...),
    /// each already AssuredAfterFailure() so this still runs even when an earlier target failed.
    /// Deliberately NOT called from OnBuildFinished itself: resolving ICoreService needs
    /// IBuildContextMutator, which only exists once CoreBoot has completed - if CoreBoot itself is
    /// what failed, this resolve throws too, but that now surfaces as a normal, clearly-logged
    /// target failure (same as CoreBoot's own exception) instead of a second, more confusing
    /// exception inside the lifecycle hook.
    /// </summary>
    void SetFinalMessage();
}
