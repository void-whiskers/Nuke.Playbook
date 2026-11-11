using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Internal;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.EntityFramework;
using Nuke.Playbook.File;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Meta.Internal;
using Nuke.Playbook.Sql;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.TestHelpers;

/// <summary>
/// A repository of packages on a real temporary directory, planned with the real plugin components and then versioned
/// the way <c>CoreService.CalculateComponents</c> does it: every versioning component runs its first pass, then every
/// one runs its second, over the same set of changed items. The components run in the order the generator registers
/// the plugins: docker, then dotnet, then entity framework.
/// </summary>
public sealed class VersioningRepo : IDisposable
{
    private readonly FakeBuildContext _buildContext = new();
    private readonly FileSystem _fileSystem = new();
    private readonly AbsolutePath _root = (AbsolutePath)Path.Combine(Path.GetTempPath(), $"playbook-versioning-{Guid.NewGuid():N}");

    public VersioningRepo()
    {
        this._fileSystem.Directory.CreateDirectory(this._root);
    }

    public AbsolutePath Root => this._root;

    public void Dispose()
    {
        if (this._fileSystem.Directory.Exists(this._root))
        {
            this._fileSystem.Directory.Delete(this._root, recursive: true);
        }
    }

    /// <summary>Writes a file, creating its folders. The path is relative to the repository root.</summary>
    public VersioningRepo With(string path, string content = "")
    {
        this._fileSystem.SafeWriteAllText(this._root / path, content);
        return this;
    }

    /// <summary>Adds every file of an embedded fixture - see <see cref="EmbeddedFixture"/>.</summary>
    public VersioningRepo Fixture(string name)
    {
        foreach (var (path, content) in EmbeddedFixture.Files(name))
        {
            this.With(path, content);
        }

        return this;
    }

    /// <summary>Changes a file that is already there, e.g. to vary one setting of a fixture.</summary>
    public VersioningRepo Edit(string path, Func<string, string> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return this.With(path, change(this._fileSystem.File.ReadAllText(this._root / path)));
    }

    /// <summary>
    /// Which packages end up in the changed set when <paramref name="changedPackages"/> have changed files (and
    /// <paramref name="changedFiles"/> are among the changed files), after <paramref name="passes"/> passes.
    /// </summary>
    public IReadOnlyCollection<string> Versioned(string[] changedPackages, string[] changedFiles = null!, int passes = 2)
    {
        var items = this.Plan();
        var solution = this.WriteSolution(items);

        var dotnet = new DotnetComponent(
            new DotNetSettings
            {
                Configuration = "Release",
                DotnetTempDirectory = this._root / ".build_temp" / "dotnet",
                NuGetPackageDirectory = this._root / "packages",
                NuGetPromoteDirectory = this._root / "promote",
            },
            new SolutionState(solution),
            Images(this._buildContext, this._fileSystem),
            this._fileSystem,
            new FakeBuildEnvironment { RootDirectory = this._root });

        // the order the generator registers them in
        IVersionActions[] components = [new DockerComponent(Images(this._buildContext, this._fileSystem)), dotnet, new EntityFrameworkComponent(this._fileSystem)];

        var baseVersions = items.ToHashSet();
        var changed = items.Where(i => changedPackages.Contains(i.Name) && !i.HasAction<IUnversioned>()).ToHashSet();
        var context = new BuildVersioningContext(changed, baseVersions, (changedFiles ?? []).Select(f => this._root / f).ToHashSet());

        for (var pass = 0; pass < passes; pass++)
        {
            foreach (var component in components)
            {
                component.ApplyVersioning(context, secondPass: pass > 0);
            }
        }

        return context.Changes.Select(i => i.Name).Order(StringComparer.Ordinal).ToArray();
    }

    private List<VersionedBuildItem> Plan()
    {
        IBuildComponent[] components =
        [
            new DockerComponent(Images(this._buildContext, this._fileSystem)),
            new DotnetComponent(
                new DotNetSettings { Configuration = "Release", DotnetTempDirectory = this._root, NuGetPackageDirectory = this._root, NuGetPromoteDirectory = this._root },
                new SolutionState(null),
                Images(this._buildContext, this._fileSystem),
                this._fileSystem,
                new FakeBuildEnvironment { RootDirectory = this._root }),
            new SqlComponent(Images(this._buildContext, this._fileSystem), new Engines()),
            new EntityFrameworkComponent(this._fileSystem),
        ];

        var contexts = new List<BuildActionsContext>();
        foreach (var file in MetaFiles.DiscoverMetaFiles(this._fileSystem, this._root).ParsedFiles.OrderBy(f => f.Path.ToString(), StringComparer.Ordinal))
        {
            var meta = new MetaFileContext { File = file };
            foreach (var component in components)
            {
                component.CreateActions(meta);
            }

            contexts.Add(new BuildActionsContext(meta));
        }

        var errors = contexts.Where(c => c.HasErrors).Select(c => $"{c.Item.Name}: {string.Join("; ", c.Errors)}").ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidOperationException($"The test repository's meta files are invalid: {string.Join(" | ", errors)}");
        }

        return contexts.Select(c => c.Item.AsVersioned(new VersionSet { Original = new Version(1, 0, 0), Updated = null })).ToList();
    }

    // the solution the dotnet component walks for project references: every compiled project in the repository
    private AbsolutePath WriteSolution(IEnumerable<VersionedBuildItem> items)
    {
        var solution = this._root / ".build_temp" / "dotnet" / "build.sln";
        var projects = items
            .Where(i => i.HasAction<DotnetCompilation>())
            .Select(i => i.ExtractActions<DotnetCompilation>().Single().ProjectFile)
            .Select(p => $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{p.NameWithoutExtension}\", \"{Path.GetRelativePath(solution.Parent, p).Replace('/', '\\')}\", \"{{{Guid.NewGuid()}}}\"\nEndProject");

        this._fileSystem.SafeWriteAllText(solution, "Microsoft Visual Studio Solution File, Format Version 12.00\n" + string.Join("\n", projects) + "\nGlobal\nEndGlobal\n");
        return solution;
    }

    private static DockerImageResolver Images(FakeBuildContext buildContext, IFileSystem fileSystem) => new(new Namer(), buildContext, fileSystem);

    private sealed class Namer : IDockerArtifactNamer
    {
        public DockerArtifactName NameFor(string name) => new(name, name, $"registry/org/{name}", "org");
    }

    private sealed class Engines : ISqlEngineRegistry
    {
        public bool HasEngine(Dialect dialect) => true;

        public IDatabaseEngine GetEngine(Dialect dialect) => throw new NotSupportedException();
    }

    private sealed class SolutionState : IDotNetSolutionState
    {
        public SolutionState(AbsolutePath? build)
        {
            this.BuildSolutionPath = build;
        }

        public AbsolutePath? BuildSolutionPath { get; }

        public AbsolutePath? UnitTestSolutionPath => null;

        public AbsolutePath? IntegrationTestSolutionPath => null;
    }
}
