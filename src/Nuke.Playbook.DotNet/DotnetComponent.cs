using System.IO.Abstractions;
using System.Xml.Linq;
using Nuke.Common.IO;
using Nuke.Common.ProjectModel;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Internal;
using Nuke.Playbook.DotNet.Meta;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Meta;
using Nuke.Playbook.Paket.Template;
using Serilog;

namespace Nuke.Playbook.DotNet;

public sealed class DotnetComponent : IVersionActions
{
    private readonly IBuildEnvironment _environment;
    private readonly IFileSystem _fileSystem;
    private readonly IDockerImageResolver _images;
    private readonly DotNetSettings _settings;
    private readonly IDotNetSolutionState _solutionState;

    // referenced project file => every project file that (transitively) depends on it. built once from the
    // solution and reused across the two ApplyVersioning passes, since parsing every csproj is not free.
    private Dictionary<AbsolutePath, HashSet<AbsolutePath>>? _dependentsByReferencedProject;

    public DotnetComponent(DotNetSettings settings, IDotNetSolutionState solutionState, IDockerImageResolver images, IFileSystem fileSystem, IBuildEnvironment environment)
    {
        this._settings = settings;
        this._solutionState = solutionState;
        this._images = images;
        this._fileSystem = fileSystem;
        this._environment = environment;
    }

    public void CreateActions(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // find any custom nuget packages
        if (!context.File.HasAllTables("package", "dotnet"))
        {
            return;
        }

        var package = context.GetPackageInfo<DotNetPackageType>();
        var projectFile = context.GetProjectFile(this._fileSystem);
        if (projectFile == null)
        {
            context.AddError($"[dotnet] needs .csproj or .fsproj or .vbproj, could not find next to the meta file. Expected: '{context.File.Name}.*proj'");
            return;
        }

        switch (package.Type)
        {
            case DotNetPackageType.Library:
                AddLibraryActions(context, projectFile);
                break;
            case DotNetPackageType.Executable:
                this.AddExecutableActions(context, projectFile);
                break;
            case DotNetPackageType.Assembly:
                AddCompilation(context, projectFile, versioned: true);
                break;
            case DotNetPackageType.UnitTest:
            case DotNetPackageType.IntegrationTest:
                AddTestActions(context, projectFile, package.Type.Value);
                break;
            case DotNetPackageType.CliTool:
                // always packed, and only dotnet pack can pack one: the tool properties (PackAsTool,
                // ToolCommandName) live in the project file.
                if (!PaketIsInvalidFor(context, "cli tool"))
                {
                    AddPackActions(context, projectFile, new DotnetTool { ProjectFile = projectFile, Name = context.File.Name });
                }

                break;
            case DotNetPackageType.Analyser:
                // always packed as its own package, and only dotnet pack can pack one: the analyser properties
                // (IncludeBuildOutput, BuildOutputTargetFolder, ...) live in the project file. One that should
                // ship inside the package referencing it is an Assembly instead.
                if (!PaketIsInvalidFor(context, "analyser"))
                {
                    AddPackActions(context, projectFile, new DotnetAnalyser { ProjectFile = projectFile, Name = context.File.Name });
                }

                break;
            default:
                context.AddError($"'{package.Contents ?? "Unknown"}' is not a valid Dotnet package type.");
                break;
        }
    }

    public void ApplyVersioning(BuildVersioningContext context, bool secondPass = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        // first pass, check to see if dependencies have changed 
        if (!secondPass)
        {
            this.MarkCompilationsWhenPaketFilesChanged(context);
        }

        // work out if there are any unversioned base items, if there are then run dependency logic 
        var baseItemsNotYetVersioned = context.BaseVersions
            .Where(c => c.HasAction<DotnetCompilation>())
            .LeftJoin(context.Changes
                .Where(c => c.HasAction<DotnetCompilation>()
                ), i => i.Name, i => i.Name, (l, r) => l);

        if (!baseItemsNotYetVersioned.Any())
        {
            // there's nothing left unversioned, no point in running references logic 
            return;
        }

        this._dependentsByReferencedProject ??= this.BuildDependentsLookup(context);
        this.MarkDependentsOfChangedProjects(context, this._dependentsByReferencedProject);

        // lookup is only needed across the two passes for a single CoreBoot run
        if (secondPass)
        {
            this._dependentsByReferencedProject = null;
        }
    }

    // an executable is published, and always shipped as a docker application image
    private void AddExecutableActions(MetaFileContext context, AbsolutePath projectFile)
    {
        var publish = context.GetDotnetPublishInfo();

        // every missing setting is reported, not just the first
        var selfContained = publish.SelfContained;
        var targetFramework = publish.TargetFramework;
        var valid = context.Require(selfContained.HasValue, "[dotnet] needs 'selfContained(bool)' when contents are 'executable'");
        valid &= context.Require(!string.IsNullOrWhiteSpace(publish.TargetFramework), "[dotnet] needs 'targetFramework' when contents are 'executable'");
        valid &= context.Require(publish.SelfContained != true || !string.IsNullOrWhiteSpace(publish.Runtime), "[dotnet] when selfContained=True Runtime must be specified");
        if (!valid || selfContained == null || string.IsNullOrWhiteSpace(targetFramework))
        {
            return;
        }

        AddCompilation(context, projectFile, versioned: true);
        context.AddAction(new DotnetPublish
        {
            ProjectFile = projectFile,
            SelfContained = selfContained.Value,
            TargetFramework = targetFramework,
            Runtime = publish.Runtime,
        });

        var docker = this._images.Read(context);
        if (docker == null)
        {
            context.AddError("Skipped dotnet application docker image as was unable to parse docker info");
            return;
        }

        var dockerFile = this._images.SingleDockerFile(context, docker, "dotnet application");
        if (dockerFile != null)
        {
            // run the build in the expected publish directory of the executable
            context.AddAction(this._images.CreateApplicationImage(
                docker,
                dockerFile,
                rootDir: dockerFile.File.Parent / "bin" / this._settings.Configuration / publish.TargetFramework / "publish"));
        }
    }

    // test projects are compiled (never versioned) and run
    private static void AddTestActions(MetaFileContext context, AbsolutePath projectFile, DotNetPackageType kind)
    {
        var coverage = context.File.Data.Get("coverage", n => new CoverageMeta
        {
            Includes = n.GetStringList("includes") ?? [],
            Excludes = n.GetStringList("excludes") ?? [],
        });

        AddCompilation(context, projectFile, versioned: false);
        if (kind == DotNetPackageType.IntegrationTest)
        {
            context.AddAction(new DotnetIntegrationTest
            {
                ProjectFile = projectFile,
                CoverageExcludes = coverage?.Excludes ?? [],
                CoverageIncludes = coverage?.Includes ?? [],
            });
        }
        else
        {
            context.AddAction(new DotnetUnitTest
            {
                ProjectFile = projectFile,
                CoverageExcludes = coverage?.Excludes ?? [],
                CoverageIncludes = coverage?.Includes ?? [],
            });
        }
    }

    private static void AddCompilation(MetaFileContext context, AbsolutePath projectFile, bool versioned) =>
        context.AddAction(new DotnetCompilation
        {
            ProjectFile = projectFile,
            Versioned = versioned,
        });

    // compiles the project and packs it as a nuget package: with paket if the meta file has a [paket] table, with
    // dotnet pack if it doesn't.
    private static void AddLibraryActions(MetaFileContext context, AbsolutePath projectFile)
    {
        var paket = context.GetPaketInfo();

        if (paket == null)
        {
            AddPackActions(context, projectFile, new DotnetPack { ProjectFile = projectFile, Name = context.File.Name });
            return;
        }

        AddCompilation(context, projectFile, versioned: true);
        context.AddAction(new PaketFile
        {
            TemplateType = TemplateType.Project,
            Dependencies = paket.Dependencies,
            Files = paket.Files,
            Options = paket.Options
        });
        context.AddAction(new PaketPackage
        {
            Name = context.File.Name,
        });
    }

    // true (and an error added) if the meta file has a [paket] table, for contents paket can't pack.
    private static bool PaketIsInvalidFor(MetaFileContext context, string contents)
    {
        if (context.GetPaketInfo() == null)
        {
            return false;
        }

        context.AddError($"[paket] is not valid when contents are '{contents}', paket can't pack one. Set the pack properties in the project file instead");
        return true;
    }

    private static void AddPackActions(MetaFileContext context, AbsolutePath projectFile, DotnetPack pack)
    {
        AddCompilation(context, projectFile, versioned: true);
        context.AddAction(pack);
    }

    private void MarkCompilationsWhenPaketFilesChanged(BuildVersioningContext context)
    {
        // if paket deps, paket lock have changed, all dotnet compilations need rebuilding, if we do that we can skip the per project stuff
        // not very elegant, if paket base files changed everything is versioned, we're not working out which packages changed and who uses them. 
        // perhaps one day, would need to load the diff for the files changed and work lots of stuff out. 
        var paketLock = this._environment.RootDirectory / "paket.lock";
        var paketDeps = this._environment.RootDirectory / "paket.dependencies";

        if (context.ChangedFiles.Contains(paketLock) || context.ChangedFiles.Contains(paketDeps))
        {
            foreach (var dep in context.BaseVersions.Where(i => i.HasAction<DotnetCompilation>() && i.ItemFolder.ContainsFile("paket.references")))
            {
                if (context.MarkVersioned(dep))
                {
                    Log.Information("DotNet component '{dependent}' added to versioning list as paket deps or lock have changed.", dep.Name);
                }
            }
        }

        // normal dotnet is fun:
        // project file is covered by the toml file lookup 
        // dir.packages.props almost like paket deps/lock?
        // any other ways to specify packages elsewhere? 
        // nuget has lock files now too so cover that case too. 
        // also again, not working out who's using what package as that's a ball ache
    }

    private void MarkDependentsOfChangedProjects(BuildVersioningContext context, Dictionary<AbsolutePath, HashSet<AbsolutePath>> dependentsByReferencedProject)
    {
        // project file => the BaseVersions item that owns it, so a dependent project file can be turned back
        // into something we can pass to context.MarkVersioned()
        var itemsByProjectFile = context.BaseVersions
            .Where(item => item.HasAction<DotnetCompilation>())
            .Select(item => (Item: item, ProjectFile: item.GetProjectFile(this._fileSystem)))
            // the Where drops the items with no project file, which LINQ cannot carry into the key selector
            .Where(x => x.ProjectFile is not null)
            .ToDictionary(x => x.ProjectFile!, x => x.Item);

        // walk outwards from every currently changed dotnet compilation, marking anything that depends on it
        // (directly or transitively) as changed too - i.e. project => the entire list of projects built on top of it
        var toVisit = new Queue<AbsolutePath>(context.Changes
            .Where(item => item.HasAction<DotnetCompilation>())
            .Select(item => item.GetProjectFile(this._fileSystem))
            .Where(projectFile => projectFile != null)!);

        var visited = new HashSet<AbsolutePath>(toVisit);

        while (toVisit.Count > 0)
        {
            var projectFile = toVisit.Dequeue();

            if (!dependentsByReferencedProject.TryGetValue(projectFile, out var dependents))
            {
                continue;
            }

            if (itemsByProjectFile.TryGetValue(projectFile, out var project))
            {
                foreach (var dependent in dependents)
                {
                    if (itemsByProjectFile.TryGetValue(dependent, out var dependentItem) && context.MarkVersioned(dependentItem))
                    {
                        Log.Information("DotNet component '{dependent}' added to versioning list as another dotnet component '{project}' it relies on has pending changes", dependentItem.Name, project.Name);
                    }

                    if (visited.Add(dependent))
                    {
                        toVisit.Enqueue(dependent);
                    }
                }
            }
        }
    }

    private Dictionary<AbsolutePath, HashSet<AbsolutePath>> BuildDependentsLookup(BuildVersioningContext context)
    {
        var lookup = new Dictionary<AbsolutePath, HashSet<AbsolutePath>>();

        this.AddProjectReferences(lookup);
        this.AddPackageDependencies(lookup, context);

        return lookup;
    }

    private void AddProjectReferences(Dictionary<AbsolutePath, HashSet<AbsolutePath>> lookup)
    {
        if (this._solutionState.BuildSolutionPath == null)
        {
            return;
        }

        var solution = SolutionModelTasks.ParseSolution(this._solutionState.BuildSolutionPath);

        foreach (var project in solution.AllProjects)
        {
            if (!this._fileSystem.File.Exists(project.Path))
            {
                continue;
            }

            foreach (var reference in GetProjectReferences(project.Path))
            {
                AddDependent(lookup, reference, project.Path);
            }
        }
    }

    // a package that lists another package built in this repo in its [paket] dependencies (an analyser is packed and
    // depended on, not referenced) depends on that package's project just as if it had referenced it.
    private void AddPackageDependencies(Dictionary<AbsolutePath, HashSet<AbsolutePath>> lookup, BuildVersioningContext context)
    {
        var projectsByPackage = new Dictionary<string, AbsolutePath>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in context.BaseVersions.Where(i => i.HasAction<DotnetCompilation>()))
        {
            var projectFile = item.GetProjectFile(this._fileSystem);
            if (projectFile == null)
            {
                continue;
            }

            foreach (var artifact in item.ExtractActions<ILibraryArtifact>())
            {
                projectsByPackage.TryAdd(artifact.NativeName, projectFile);
            }
        }

        foreach (var item in context.BaseVersions.Where(i => i.HasAction<DotnetCompilation>() && i.HasAction<PaketFile>()))
        {
            var projectFile = item.GetProjectFile(this._fileSystem);
            if (projectFile == null)
            {
                continue;
            }

            // an entry is a package id, optionally followed by a version constraint
            var dependencyIds = item.ExtractActions<PaketFile>()
                .SelectMany(file => file.Dependencies)
                .Select(dependency => dependency.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault());

            foreach (var id in dependencyIds)
            {
                if (id != null && projectsByPackage.TryGetValue(id, out var dependencyProject))
                {
                    AddDependent(lookup, dependencyProject, projectFile);
                }
            }
        }
    }

    private static void AddDependent(Dictionary<AbsolutePath, HashSet<AbsolutePath>> lookup, AbsolutePath referenced, AbsolutePath dependent)
    {
        if (!lookup.TryGetValue(referenced, out var dependents))
        {
            dependents = [];
            lookup[referenced] = dependents;
        }

        dependents.Add(dependent);
    }

    private static IEnumerable<AbsolutePath> GetProjectReferences(AbsolutePath projectFile)
    {
        var document = XDocument.Load(projectFile);

        return document.Root?
                   .Elements("ItemGroup")
                   .Elements("ProjectReference")
                   .Select(reference => (string?)reference.Attribute("Include"))
                   .OfType<string>()
                   .Where(include => !string.IsNullOrWhiteSpace(include))
                   .Select(include => projectFile.Parent / include)
               ?? [];
    }
}
