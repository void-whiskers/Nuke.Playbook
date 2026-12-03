using System.IO.Abstractions;
using Nuke.Common;
using Nuke.Common.Git;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Internal;
using SimpleInjector;

namespace Nuke.Playbook.Extension;

public interface IBase : INukeBuild
{
    // The single static entry point to the DI container. There used to be a separate PlaybookServices class
    // holding this; folded onto IBase directly (C# 8+ allows static interface members) since IBase
    // is already the one place every plugin interface and Playbook itself reaches the container
    // from via the Services instance property below - no reason to keep a second, differently-named
    // static surface around it. Only IBase's own default bodies, Build.cs, and Playbook.cs (via
    // ((IBase)this), since default interface members aren't visible through a class-typed `this`)
    // touch these directly; everything else goes through Services/ExecutesFromDi
    // (Extension/Targets.cs).
    private static Container? _container;
    private static IPluginContext? _pluginContext;
    private static IArtGallery? _gallery;
    private static IReadOnlyList<PluginRegistration>? _additionalPlugins;
    private static TargetGraphState? _targetGraphState;

    /// <summary>
    /// Whether Bootstrap() has run yet - equivalent to the old BuildContext.HasStarted, kept here
    /// (rather than on IBuildContext) so it stays answerable even if bootstrap itself never
    /// completed, e.g. during failure handling that runs before/around it.
    /// </summary>
    public static bool IsBootstrapped => _container != null;

    public static Container Container =>
        _container ?? throw new InvalidOperationException(
            "DI container has not been created yet: it is built by CoreBoot, so nothing may touch IBase.Container before the CoreBoot target runs.");

    /// <summary>
    /// The values known straight from BuildInitOptions, before the container even exists - built
    /// once by Initialise and handed to each IPlaybookPlugin's Register. This is NOT
    /// a pre-lock view onto IBuildContext: it's a separate object (Internal/PluginContext.cs).
    /// IBuildContext is constructed fresh inside CoreBoot (once git/PR info is available) and
    /// registered there - from that point on it's reachable only via Container.GetInstance&lt;IBuildContext&gt;(),
    /// never through a static accessor here.
    /// </summary>
    internal static IPluginContext PluginContext =>
        _pluginContext ?? throw new InvalidOperationException("Plugin context has not been constructed yet.");

    /// <summary>Plugins from BuildInitOptions to run after the generated ones - see there. Empty for a real build.</summary>
    internal static IReadOnlyList<PluginRegistration> AdditionalPlugins => _additionalPlugins ?? [];

    /// <summary>Gallery from BuildInitOptions, stashed for CoreBoot to construct IBuildContext with.</summary>
    internal static IArtGallery Gallery =>
        _gallery ?? throw new InvalidOperationException("IBase.Initialise has not run yet.");

    /// <summary>
    /// Which targets have been .Extends()'d, and which are voidable/voided (Extension/Targets.cs).
    /// Real per-build instance state reached via a static field rather than a container resolve,
    /// because Targets.Extends() runs while Nuke is still evaluating every Target property getter to
    /// build the graph, which happens before any plugin's Register has run.
    /// </summary>
    internal static TargetGraphState TargetGraphState =>
        _targetGraphState ?? throw new InvalidOperationException("IBase.Initialise has not run yet.");

    /// <summary>
    /// The banner Playbook.OnBuildFinished() prints, computed by ICoreService.SetFinalMessage and
    /// wired onto every top-level target (FullBuild, QuickBuild, ...) via ExecutesFromDi - see
    /// ICoreService.SetFinalMessage's own doc comment for why this can't just be computed inline in
    /// OnBuildFinished. Null means none of those targets got far enough to set it (the container
    /// itself never bootstrapped, or something failed before any AssuredAfterFailure target ran) -
    /// OnBuildFinished falls back to a generic message in that case, without touching DI at all.
    /// </summary>
    internal string? FinalMessage { get; set; }

    /// <summary>
    /// Each plugin's registration, generated onto the concrete build definition (see
    /// IPlaybookPlugin&lt;T&gt;) and run by CoreBoot once the core services are registered. Explicitly
    /// implemented by Playbook - internal here so only CoreBoot reaches it.
    /// </summary>
    internal IReadOnlyList<PluginRegistration> PluginRegistrations { get; }

    public Target Boot { get; }
    public Target TearDown { get; }
    public Target Setup { get; }

    public Target Promotion { get; }

    // CoreBoot, not the whole of Setup: the version bump and the container are all these need (the build items,
    // change summary and release notes are skipped for them - see CoreBootLogic)
    public Target CutMajorBranch =>
        _ =>
            _.Unlisted()
                .DependsOn(this.CoreBoot)
                .ExecutesFromDi<ICoreService>(s => s.ReleaseMajorAsync());

    // the work is its own target so the banner is still worked out when the work fails, as for every other top-level target
    public Target ReleaseMajor =>
        _ =>
            _.DependsOn(this.CutMajorBranch)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // manually triggered hotfix branch cut - creates release-x.x.x from main's HEAD for the current
    // released version bumped by a patch. Does not swap the default branch (the primary release-x.x.x
    // branch stays the one under active development). Pushed via whatever credential the job's checkout
    // is already using (deliberately not RepoToken) so the branch creation itself doesn't trigger a
    // build - CI only kicks in once real fix commits land on it.
    public Target CutHotFixBranch =>
        _ =>
            _.Unlisted()
                .DependsOn(this.CoreBoot)
                .ExecutesFromDi<ICoreService>(s => s.ReleaseHotFix());

    // the work is its own target so the banner is still worked out when the work fails, as for every other top-level target
    public Target ReleaseHotFix =>
        _ =>
            _.DependsOn(this.CutHotFixBranch)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    [GitRepository]
    public GitRepository Repository => this.TryGetValue(() => this.Repository)!; // Nuke fills it from [GitRepository] before any target runs

    [Parameter("[Local only] Reset files at the end of local builds? (default: false)", Name = "keepFiles")]
    public bool KeepFilesOnDisk => this.TryGetValue<bool?>(() => this.KeepFilesOnDisk) ?? false;

    [Parameter("[Local only] Make software bills of materials on local builds, of any branch? Only for builds that ask for them (WithSbom) (default: false)", Name = "localSbom")]
    public bool LocalSbom => this.TryGetValue<bool?>(() => this.LocalSbom) ?? false;

    [Parameter("Repository Admin Token for swapping base branches around. Required in CI [env:NUKE_REPOTOKEN]")]
    public string RepoToken => this.TryGetValue<string?>(() => this.RepoToken) ?? throw new InvalidOperationException("NUKE_REPOTOKEN must be set in CI");

    public Target CoreCleanup =>
        _ =>
            _.Extends(this.TearDown)
                .AssuredAfterFailure()
                .After(this.CoreWorkflowTasks)
                .ExecutesFromDi<ICoreService>(s => s.CleanupAsync());

    public Target CoreWorkflowTasks =>
        _ =>
            _.Extends(this.TearDown)
                .AssuredAfterFailure()
                .OnlyWhenAWorkflowBuild()
                .ExecutesFromDi<ICoreService>(s => s.RunWorkflowTasksAsync());

    // the one core target, and the only one that runs before Setup: it registers the core services,
    // runs every plugin's registration (PluginRegistrations, generated onto the build definition) over
    // the top of them, verifies the container, gathers repository/CI info (git calls, a couple of
    // GitHub HTTP calls) to work out this build's version + PR info, then prepares the build itself -
    // build items, change summary, component versions, release notes (ICoreService.PrepareBuildAsync).
    // Folded into one target so the order of those steps is controlled by data flow instead of
    // .After() edges between targets sharing state. A plugin extends the build through the
    // IBuildComponents it registers, which run inside that step. Genuinely async. From the end of this
    // target IBuildContext is complete, and reachable only via Container.GetInstance<IBuildContext>().
    // See CoreBootLogic.RunAsync.
    public Target CoreBoot =>
        _ =>
            _.Extends(this.Boot)
                .Unlisted()
                .Executes(() => CoreBootLogic.RunAsync(this));

    /// <summary>
    /// The first half of the composition root. Called once, by Build.Run&lt;T&gt;(), before Nuke has
    /// constructed the build instance or bound any [Parameter]: it keeps only what must exist before
    /// the target graph does - TargetGraphState (Targets.Extends() runs while Nuke is still evaluating
    /// every Target getter) - and stashes what is known straight from BuildInitOptions (PluginContext,
    /// Gallery, AdditionalPlugins). Meta-file discovery and IBuildContext need [Parameter]-bound
    /// values and git/PR info, so they wait for CoreBoot.
    /// </summary>
    internal static void Initialise(BuildInitOptions options)
    {
        _targetGraphState = new TargetGraphState();
        _pluginContext = new PluginContext(options.RootDirectory, options.Name, options.StaticVersioning, options.SbomPackageId, options.FileSystem ?? new FileSystem(), options.Tone);
        _gallery = options.Gallery;
        _additionalPlugins = options.AdditionalPlugins;
    }

    /// <summary>
    /// The second half of the composition root - the only place that builds the container from
    /// scratch, called first thing by CoreBoot. Registers the small set of always-there singletons no
    /// plugin or parameter affects; CoreBoot then registers the rest of the core services and runs each
    /// plugin's IPlaybookPlugin.Register over the top. Nothing else should ever call
    /// Container.Register(...)/RegisterInstance(...) directly.
    /// </summary>
    internal static void CreateContainer()
    {
        _container = new Container();
        _container.Options.DefaultLifestyle = Lifestyle.Singleton;
        // plugins register after the core services (CoreBoot), so a plugin re-registering a core
        // type is a deliberate override rather than an error.
        _container.Options.AllowOverridingRegistrations = true;
        _container.Register<IBuildComponentRegistry, BuildComponentRegistry>();

        // SimpleInjector throws on GetAllInstances<T>() for a collection nothing has registered into -
        // register it empty up front so a build with no plugins (or before any have registered) still
        // resolves/verifies cleanly; plugins append their components into this same collection later.
        _container.Collection.Register<IBuildComponent>(Type.EmptyTypes);

        _container.RegisterInstance<IFileSystem>(PluginContext.FileSystem);
    }
}
