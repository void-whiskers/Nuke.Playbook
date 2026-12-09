using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Nuke.Common;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Internal;
using Serilog;

namespace Nuke.Playbook;

[SuppressMessage("Naming", "CA1724", Justification = "Playbook is the public base class every build derives from")]
[SuppressMessage("Naming", "MA0049", Justification = "Playbook is the public base class every build derives from; the namespace is named for the library")]
public class Playbook : NukeBuild, ICompile, IDeploy, ILint, IPackage, ITest
{
    #region Nuke Integration

    // backs IBase.FinalMessage - see that member's doc comment. Explicit implementation: C# requires
    // implicit interface implementations to be public even when the interface member itself is
    // internal, and this deliberately isn't a public property on the build surface (Nuke's own
    // tooling reflects over public members). Read via ((IBase)this) below, same as IBase.cs's own
    // note on default/internal interface members not being visible through a class-typed `this`.
    // Computed by ICoreService.SetFinalMessage, wired onto every top-level target below;
    // OnBuildFinished only ever reads it.
    string? IBase.FinalMessage { get; set; }

    /// <summary>
    /// Each plugin's registration, in the order they must run. Overridden by the Nuke.Playbook.Generators
    /// source generator on the concrete build definition (which therefore has to be partial) - never
    /// overridden by hand. Invoked by IBase.CoreBoot once the core services are registered.
    /// </summary>
    protected virtual IReadOnlyList<PluginRegistration> PluginRegistrations => [];

    // same as FinalMessage above: internal on IBase so CoreBoot can reach the protected hook.
    IReadOnlyList<PluginRegistration> IBase.PluginRegistrations => this.PluginRegistrations;

    /// <summary>
    /// Method that is invoked after the build has finished (successful or failed).
    /// </summary>
    protected override void OnBuildFinished()
    {
        // FinalMessage is set by ICoreService.SetFinalMessage, run from the top-level target that
        // was actually invoked (FullBuild, QuickBuild, ...) - never resolved from the container here.
        // Null means that never happened (container never bootstrapped, or the failure was early
        // enough that no AssuredAfterFailure target got to run) - this branch used to try resolving
        // IBuildContext to build a message anyway, which threw and masked whatever actually failed.
        var finalMessage = ((IBase)this).FinalMessage;
        if (finalMessage != null)
        {
#pragma warning disable CA2254
            Log.Information(this.IsFailing
                ? "Oh no, that didn't work!!\r\n{message}"
                : "Hooray it passed!!\r\n{message}", finalMessage);
#pragma warning restore CA2254
        }
        else
        {
            Log.Information("It started but never set an output, you must have been doing something fun...");
        }

        // moved here from each public target's own Executes body - OnBuildFinished always runs
        // after target execution completes (success or failure), so disposing from a target body
        // used to throw ObjectDisposedException here on every real build, the instant the target
        // that ran had already disposed the container. Guarded by IsBootstrapped rather than
        // unconditional, since FinalMessage being null no longer implies the container exists (it
        // used to be implied by the resolve above having thrown first). Sync Dispose(), not
        // DisposeAsync() - this override isn't async, and nothing the container holds needs an
        // async teardown path.
        if (IBase.IsBootstrapped)
        {
            IBase.Container.Dispose();
        }

        base.OnBuildFinished();
    }

    /// <summary>
    /// Method that is invoked after build instance is initialized. I.e., value injection and requirement validation has finished.
    /// </summary>
    protected override void OnBuildInitialized()
    {
        // this runs before Nuke evaluates any Target property getter, let alone executes one - the
        // two calls below MUST happen here rather than in a target body (CoreBoot included), since
        // Targets.Voidable affects how the graph itself gets built, which happens right after this
        // method returns. Nothing else needs to be here: repository/CI setup, build version/PR
        // calculation, and IFileRegistry's registration all moved to IBase.CoreBoot - the actual
        // "boot target that always runs first" - once [Parameter]s are bound and a real Target
        // (rather than this lifecycle hook) can do the DI registration/async work involved.
        LogVersionInfo();

        // we may or may not package/deploy things in certain builds
        Targets.Voidable(this.Package);
        Targets.Voidable(this.Sbom);
        Targets.Voidable(this.Deploy);

        base.OnBuildInitialized();
    }

    private static void LogVersionInfo()
    {
        var versionInfo =
            AppDomain.CurrentDomain.GetAssemblies().Select(asm => new
            {
                Assembly = asm,
                NameInfo = asm.GetName()
            }).Where(a =>
                a.NameInfo.Name?.StartsWith("Nuke.Playbook", StringComparison.InvariantCultureIgnoreCase) == true)
                // the Where above keeps only assemblies that have a name
                .ToDictionary(a => a.NameInfo.Name!, a =>
                {
                    var assemblyVersion =
                        a.Assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
                                .FirstOrDefault() as
                            AssemblyInformationalVersionAttribute;

                    var fallBack = FileVersionInfo.GetVersionInfo(a.Assembly.Location);
                    return assemblyVersion?.InformationalVersion ?? fallBack.FileVersion;
                }, StringComparer.Ordinal);

        Log.Information("BuildTools Version info:");

        foreach (var version in versionInfo)
        {
            Log.Information("{library} ~> {version}", version.Key, version.Value);
        }
    }


    public static int Run<T>()
        where T : Playbook, new() =>
        Execute<T>(t => t.FullBuild);

    public static int Run<T>(PlaybookTarget target)
        where T : Playbook, new() =>
        target switch
        {
            PlaybookTarget.FullBuild => Execute<T>(t => t.FullBuild),
            PlaybookTarget.Promote => Execute<T>(t => t.Promote),
            PlaybookTarget.ReleaseMajor => Execute<T>(t => ((IBase)t).ReleaseMajor),
            PlaybookTarget.ReleaseHotFix => Execute<T>(t => ((IBase)t).ReleaseHotFix),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

    #endregion

    #region Extension Targets

    /*
     * Placeholder Targets, these do not have an executes statement as they do not have work to do.
     * Build components will Extend these targets in order to apply their actions at the right time in the build.
     * each step will only run and trigger sub steps if they are extended by a build component step.
     */

    public Target Boot =>
        _ => _.Unlisted().Before(this.Setup).OnlyWhenHasSteps(this.Boot, "boot");

    public Target Setup =>
        _ => _.Unlisted()
            .OnlyWhenHasSteps(this.Setup, "setup")
            .Before(this.Lint)
            .Before(this.Promotion);

    public Target Lint =>
        _ =>
            _.Unlisted()
                .Before(this.PreCompile)
                .OnlyWhenHasSteps(this.Lint, "lint")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target PreCompile =>
        _ =>
            _.Unlisted()
                .Before(this.Compile)
                .OnlyWhenHasSteps(this.PreCompile, "pre compile")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target Compile =>
        _ =>
            _.Unlisted()
                .Before(this.Test)
                .OnlyWhenHasSteps(this.Compile, "compile")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target Test =>
        _ =>
            _.Unlisted()
                .Before(this.PostTest)
                .OnlyWhenHasSteps(this.Test, "test")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target PostTest =>
        _ =>
            _.Unlisted()
                .Before(this.Package)
                .OnlyWhenHasSteps(this.PostTest, "post test")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target Package =>
        _ =>
            _.Unlisted()
                .Before(this.Publish)
                .OnlyWhenHasSteps(this.Package, "package")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    // between packaging and publishing: the images are built and loaded by now, and the bills of materials are made from them, from the projects, and packed
    public Target Sbom =>
        _ =>
            _.Unlisted()
                .After(this.Package)
                .Before(this.Publish)
                .OnlyWhenHasSteps(this.Sbom, "software bill of materials")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target Publish =>
        _ =>
            _.Unlisted()
                .Before(this.Deploy)
                .OnlyWhenHasSteps(this.Publish, "publish")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);

    public Target Promotion
        =>
            _ =>
                _.Unlisted()
                    .Before(this.Deploy)
                    .OnlyWhenHasSteps(this.Promotion, "promotion")
                    .OnlyWhenARelease()
                    .WhenSkipped(DependencyBehavior.Skip);

    public Target Deploy =>
        _ =>
            _.Unlisted()
                .Before(this.TearDown)
                .OnlyWhenHasSteps(this.Deploy, "deploy")
                .OnlyWhenNotAVersioningPullRequest()
                .WhenSkipped(DependencyBehavior.Skip);


    public Target TearDown =>
        _ =>
            _.Unlisted()
                .AssuredAfterFailure()
                .OnlyWhenHasSteps(this.TearDown, "tear down");

    #endregion

    #region Public Targets

    /*
     * These are the visible targets in nuke help.
     * They combine various portions of the main process to allow access to specific portions of the process
     */


    // the full process, this is the default target nuke will invoke.
    internal Target FullBuild =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .DependsOn(this.Lint)
                .DependsOn(this.PreCompile)
                .DependsOn(this.Compile)
                .DependsOn(this.Test)
                .DependsOn(this.PostTest)
                .DependsOn(this.Package)
                .DependsOn(this.Sbom)
                .DependsOn(this.Publish)
                .DependsOn(this.Deploy)
                .DependsOn(this.TearDown)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // run a lint/build cycle
    internal Target QuickBuild =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .DependsOn(this.PreCompile)
                .DependsOn(this.Compile)
                .DependsOn(this.TearDown)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // run a lint cycle
    internal Target QuickLint =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .DependsOn(this.Lint)
                .DependsOn(this.TearDown)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // run a lint, build and package cycle for local testing
    internal Target QuickPack =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .DependsOn(this.PreCompile)
                .DependsOn(this.Compile)
                .DependsOn(this.Package)
                .DependsOn(this.TearDown)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // run a lint, build and test cycle
    internal Target QuickTest =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .DependsOn(this.PreCompile)
                .DependsOn(this.Compile)
                .DependsOn(this.Test)
                .DependsOn(this.PostTest)
                .DependsOn(this.TearDown)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // run a setup cycle which should let you know if things are correctly configured
    internal Target Init =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    // run a promotion workflow, taking a pre-built rc and converting it into production packages.
    internal Target Promote =>
        _ =>
            _.DependsOn(this.Boot)
                .DependsOn(this.Setup)
                .DependsOn(this.Promotion)
                .DependsOn(this.Deploy)
                .DependsOn(this.TearDown)
                .AssuredAfterFailure()
                .ExecutesFromDi<ICoreService>(s => s.SetFinalMessage());

    #endregion
}
