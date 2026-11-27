using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Threading.Tasks;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Meta.Internal;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.TestHelpers;

/// <summary>
/// A repository held in memory, for testing how the plugins turn meta files into actions: files are added, the real
/// meta file discovery and parsing runs over them, then each plugin component gets its chance to read each file -
/// exactly what the build does, without the build.
/// </summary>
public sealed class MetaHarness
{
    public static readonly AbsolutePath Root = (AbsolutePath)"/repo";

    private readonly MockFileSystem _fileSystem = new();

    public IFileSystem FileSystem => this._fileSystem;

    public FakeBuildContext BuildContext { get; } = new();

    /// <summary>Names every image <c>registry/org/{name}</c>, as the real namer does once docker is configured.</summary>
    public IDockerArtifactNamer ArtifactNamer { get; } = new FakeArtifactNamer();

    /// <summary>The real image resolver, over this harness's build context, namer and file system.</summary>
    public IDockerImageResolver ImageResolver => new DockerImageResolver(this.ArtifactNamer, this.BuildContext, this.FileSystem);

    /// <summary>The (parsed) meta file in <paramref name="folder"/>, as a context a component can read.</summary>
    public MetaFileContext ContextOf(string folder) =>
        new() { File = MetaFiles.DiscoverMetaFiles(this._fileSystem, Root).ParsedFiles.Single(f => string.Equals(f.Path.Parent.ToString(), (Root / folder).ToString(), StringComparison.Ordinal)) };

    /// <summary>Adds a file, relative to the repository root (replacing it if it is already there).</summary>
    public MetaHarness With(string path, string content = "")
    {
        this._fileSystem.AddFile(Root / path, new MockFileData(content));
        return this;
    }

    /// <summary>Adds every file of an embedded fixture - see <see cref="EmbeddedFixture"/>.</summary>
    public MetaHarness Fixture(string name)
    {
        foreach (var (path, content) in EmbeddedFixture.Files(name))
        {
            this.With(path, content);
        }

        return this;
    }

    /// <summary>Changes a file that is already there, e.g. to vary one setting of a fixture.</summary>
    public MetaHarness Edit(string path, Func<string, string> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return this.With(path, change(this._fileSystem.File.ReadAllText(Root / path)));
    }

    /// <summary>Takes a file away.</summary>
    public MetaHarness Without(string path)
    {
        this._fileSystem.File.Delete(Root / path);
        return this;
    }

    /// <summary>
    /// Every parsed meta file, run through <paramref name="components"/>, in the order found. Validation (<see cref="IValidateActions"/>)
    /// is asynchronous, so it is not run here - use <see cref="ParseAsync"/> to see what the validators add.
    /// </summary>
    public IReadOnlyList<MetaOutcome> Parse(params IBuildComponent[] components) =>
        Create(this.ActionContexts(components)).ToArray();

    /// <summary>As <see cref="Parse"/>, then validation sees every meta file at once, as the build does.</summary>
    public async Task<IReadOnlyList<MetaOutcome>> ParseAsync(params IBuildComponent[] components)
    {
        ArgumentNullException.ThrowIfNull(components);
        var actionContexts = this.ActionContexts(components);
        var validation = new BuildActionValidationContext(actionContexts);
        foreach (var validator in components.OfType<IValidateActions>())
        {
            await validator.ValidateActionsAsync(validation).ConfigureAwait(false);
        }

        return Create(actionContexts).ToArray();
    }

    private List<BuildActionsContext> ActionContexts(IBuildComponent[] components)
    {
        ArgumentNullException.ThrowIfNull(components);
        var contexts = new List<MetaFileContext>();
        foreach (var file in MetaFiles.DiscoverMetaFiles(this._fileSystem, Root).ParsedFiles.OrderBy(f => f.Path.ToString(), StringComparer.Ordinal))
        {
            var context = new MetaFileContext { File = file };
            foreach (var component in components)
            {
                component.CreateActions(context);
            }

            contexts.Add(context);
        }

        return contexts.Select(c => new BuildActionsContext(c)).ToList();
    }

    private static IEnumerable<MetaOutcome> Create(List<BuildActionsContext> actionContexts) => actionContexts.Select(c => new MetaOutcome(c));

    /// <summary>
    /// What the build does with the whole repository: every meta file given to every component, validated, and turned into
    /// build items - throwing, as the build does, when a meta file is invalid or nothing is produced at all.
    /// </summary>
    public Task<ImmutableArray<BuildItem>> CreateBuildItemsAsync(params IBuildComponent[] components) =>
        MetaFiles.DiscoverMetaFiles(this._fileSystem, Root).ParsedFiles.CreateBuildItemsAsync(new ComponentRegistry(components));

    /// <summary>The one meta file in <paramref name="folder"/>, run through <paramref name="components"/> (without validation).</summary>
    public MetaOutcome ParseOne(string folder, params IBuildComponent[] components) =>
        this.Parse(components).Single(o => o.Folder == Root / folder);

    /// <summary>The one meta file in <paramref name="folder"/>, run through <paramref name="components"/> and validated.</summary>
    public async Task<MetaOutcome> ParseOneAsync(string folder, params IBuildComponent[] components) =>
        (await this.ParseAsync(components).ConfigureAwait(false)).Single(o => o.Folder == Root / folder);

    private sealed class ComponentRegistry : IBuildComponentRegistry
    {
        private readonly IBuildComponent[] _components;

        public ComponentRegistry(IBuildComponent[] components)
        {
            this._components = components;
        }

        public IReadOnlyCollection<T> Components<T>() where T : class, IBuildComponent => this._components.OfType<T>().ToArray();
    }

    private sealed class FakeArtifactNamer : IDockerArtifactNamer
    {
        public DockerArtifactName NameFor(string name) => new(name, $"{name}", $"registry/org/{name}", "org");
    }
}
