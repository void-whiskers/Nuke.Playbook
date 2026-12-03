using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Cli;
using Nuke.Playbook.Cli.Internal;
using Nuke.Playbook.Component;
using Nuke.Playbook.Context;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Extension;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Internal;
using Nuke.Playbook.Internal.Retry;
using Nuke.Playbook.Meta;
using Nuke.Playbook.TestHelpers.Fakes;
using SimpleInjector;

namespace Nuke.Playbook.Tests.Internal;

[Collection(IBaseStaticState.Name)]
public class IBaseServicesTests
{
    private static AbsolutePath TestRoot => (AbsolutePath)Path.GetTempPath();

    // mirrors the plugin-registry-only slice of what IBase.CreateContainer() registers - deliberately
    // not ICoreService too, since that needs IBuildContextMutator (only registered once a build
    // context has been constructed and registered, mirroring CoreBoot below), and most tests here
    // exercise IBuildComponentRegistry in isolation without ever constructing one.
    private static void BootstrapCoreServices()
    {
        IBase.Initialise(new BuildInitOptions
        {
            Gallery = ArtGallery.Default,
            Name = "Test build",
            StaticVersioning = false,
            SbomPackageId = null,
            RootDirectory = TestRoot
        });
        IBase.CreateContainer();
    }

    [Fact]
    public void Bootstrap_ThenRegisterCoreServices_VerifySucceeds()
    {
        BootstrapCoreServices();

        var act = () => IBase.Container.Verify();

        act.Should().NotThrow();
    }

    [Fact]
    public void Resolve_WithNoComponentsRegistered_ReturnsEmptyCollection()
    {
        BootstrapCoreServices();

        var registry = IBase.Container.GetInstance<IBuildComponentRegistry>();

        registry.Should().NotBeNull();
        registry.Components<IBuildComponent>().Should().BeEmpty();
    }

    [Fact]
    public void Resolve_WithAComponentAppended_IsFoundBothByItsOwnTypeAndByAMarkerInterfaceItImplements()
    {
        BootstrapCoreServices();
        IBase.Container.Collection.Append<IBuildComponent, FakeVersioningComponent>(Lifestyle.Singleton);

        var registry = IBase.Container.GetInstance<IBuildComponentRegistry>();

        // a component is only ever appended once, under IBuildComponent - querying by a more
        // specific marker interface it also implements (IVersionActions here) must still find it,
        // matching the OfType<T>() semantics of the static BuildComponents this replaces.
        registry.Components<IBuildComponent>().Should().ContainSingle().Which.Should().BeOfType<FakeVersioningComponent>();
        registry.Components<IVersionActions>().Should().ContainSingle().Which.Should().BeOfType<FakeVersioningComponent>();
    }

    [Fact]
    public void Register_AfterAResolveHasAlreadyHappened_ThrowsFromSimpleInjectorItself()
    {
        // no custom "already locked" guard needed - SimpleInjector already fails loudly on its
        // own the moment something registers too late, which is exactly the scenario a plugin
        // that (mistakenly) registers after CoreBoot has already resolved would hit for real.
        BootstrapCoreServices();
        IBase.Container.GetInstance<IBuildComponentRegistry>();

        var act = () => IBase.Container.Register<IVersionActions, FakeVersioningComponent>();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ConstructAndRegisterBuildContext_ThenOnBuildInitializedStyleSetup_StillLetsAPluginRegisterAfterwards()
    {
        BootstrapCoreServices();
        var fileSystem = new FileSystem();
        // mirrors IBase.Initialise(...) - PluginContext is built first, straight from init options,
        // before the IBase.Container is touched.
        var pluginContext = new PluginContext(TestRoot, "test", staticVersioning: false, sbomPackageId: null, fileSystem);

        // mirrors IBase.CoreBoot/CoreBootLogic.RunAsync - IBuildContext is only ever constructed and
        // registered here, never earlier. ICoreService needs IBuildContextMutator (only resolvable
        // once this has run) and IGitClient (also registered by CoreBoot). FakeGitClient, not a real
        // GitClient - InternalBuildContext's constructor calls IGitClient.GetRepository/
        // RemoteBranchExists eagerly, and TestRoot isn't a real git repo.
        var gitClient = new FakeGitClient();
        var buildContext = new InternalBuildContext(pluginContext, ArtGallery.Default,
            new MetaFileResult { ParsedFiles = [], FailedFiles = [] }, gitClient);
        IBase.Container.RegisterInstance<IBuildEnvironment>(new FakeBuildEnvironment());
        IBase.Container.RegisterInstance<IBuildContext>(buildContext);
        IBase.Container.RegisterInstance<IBuildContextMutator>(buildContext);
        IBase.Container.RegisterInstance<IGitClient>(gitClient);
        IBase.Container.RegisterInstance<IGithubClient>(new GithubClient(new GitHubApiClientFactory()));
        IBase.Container.RegisterInstance<IRetryPolicy>(new TransientRetryPolicy(TimeProvider.System));
        IBase.Container.Register<ICoreService, CoreService>();

        // mirrors Playbook.OnBuildInitialized() - constructs directly rather than resolving, so this
        // must not lock the IBase.Container even though it runs before any plugin has had a chance to
        // register. This is the exact scenario that broke before: OnBuildInitialized used to resolve a
        // lifecycle service, which locked the IBase.Container out from under every plugin.
        using var fileRegistry = new FileRegistry(fileSystem) { KeepFilesOnDisk = true };
        IBase.Container.RegisterInstance<IFileRegistry>(fileRegistry);

        // mirrors a *Plugin target's Executes body, which runs after OnBuildInitialized but before
        // the container is verified - must still succeed.
        var act = () => IBase.Container.Collection.Append<IBuildComponent, FakeVersioningComponent>(Lifestyle.Singleton);
        act.Should().NotThrow();

        // mirrors CoreBoot verifying straight after the plugins
        IBase.Container.Verify();

        IBase.Container.GetInstance<IFileRegistry>().Should().BeSameAs(fileRegistry);
    }

    [SuppressMessage("Performance", "CA1812", Justification = "Instantiated by SimpleInjector via Collection.Append<>, not visible to static analysis")]
    private sealed class FakeVersioningComponent : IVersionActions
    {
        public void CreateActions(MetaFileContext context)
        {
        }

        public void ApplyVersioning(BuildVersioningContext context, bool secondPass = false)
        {
        }
    }
}
