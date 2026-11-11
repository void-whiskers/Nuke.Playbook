using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Template;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using Xunit;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.DotNet.Tests;

public sealed class DotnetComponentVersioningTests : IDisposable
{
    private readonly FileSystem _fileSystem = new();
    private readonly AbsolutePath _root = (AbsolutePath)Path.Combine(Path.GetTempPath(), $"playbook-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (this._fileSystem.Directory.Exists(this._root))
        {
            this._fileSystem.Directory.Delete(this._root, recursive: true);
        }
    }

    [Theory]
    [InlineData("Nuke.Playbook.Generators")]
    [InlineData("Nuke.Playbook.Generators >= 1.0")]
    public void ChangedAnalyser_VersionsAPackageThatListsItInItsPaketDependencies(string dependency)
    {
        var analyser = this.ProjectItem("Nuke.Playbook.Generators", new DotnetPack { ProjectFile = this.ProjectFile("Nuke.Playbook.Generators"), Name = "Nuke.Playbook.Generators" });
        var library = this.ProjectItem("Nuke.Playbook", new PaketFile { TemplateType = TemplateType.Project, Dependencies = [dependency] }, new PaketPackage { Name = "Nuke.Playbook" });
        var unrelated = this.ProjectItem("Other", new PaketFile { TemplateType = TemplateType.Project, Dependencies = ["Newtonsoft.Json"] }, new PaketPackage { Name = "Other" });

        var context = new BuildVersioningContext(new HashSet<VersionedBuildItem> { analyser }, [analyser, library, unrelated], new HashSet<AbsolutePath>());

        this.Component().ApplyVersioning(context, secondPass: true);

        context.Changes.Should().BeEquivalentTo([analyser, library]);
    }

    private AbsolutePath ProjectFile(string name) => this._root / name / $"{name}.csproj";

    // writes the project file next to the item's folder (as the component finds it by name) and builds a compiled item
    private VersionedBuildItem ProjectItem(string name, params IBuildAction[] actions)
    {
        var projectFile = this.ProjectFile(name);
        this._fileSystem.Directory.CreateDirectory(projectFile.Parent);
        this._fileSystem.File.WriteAllText(projectFile, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        return new VersionedBuildItem([new DotnetCompilation { ProjectFile = projectFile, Versioned = true }, .. actions])
        {
            Name = name,
            ItemFolder = projectFile.Parent,
            Version = new VersionSet { Original = Version.Empty, Updated = null },
        };
    }

    private DotnetComponent Component() =>
        new(
            new DotNetSettings
            {
                Configuration = "Release",
                DotnetTempDirectory = this._root / "dotnet",
                NuGetPackageDirectory = this._root / "packages",
                NuGetPromoteDirectory = this._root / "promote",
            },
            new NoSolution(),
            null!,
            this._fileSystem,
            new FakeBuildEnvironment { RootDirectory = this._root });

    private sealed class NoSolution : IDotNetSolutionState
    {
        public AbsolutePath? BuildSolutionPath => null;
        public AbsolutePath? UnitTestSolutionPath => null;
        public AbsolutePath? IntegrationTestSolutionPath => null;
    }
}
