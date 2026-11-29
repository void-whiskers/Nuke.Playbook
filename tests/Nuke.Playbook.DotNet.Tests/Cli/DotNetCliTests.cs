using System.IO;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.Tooling;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

// Contract tests: DotNetCli runs the real dotnet against a real (tiny, package-free) project in a temp directory. The
// ones it does not cover are Test (needs a test framework package, so a feed) and GenerateCoverageReport (needs the
// reportgenerator tool installed).
[Collection(nameof(DotNetCliFormatOutputTests))]
public class DotNetCliTests
{
    private const string Release = "Release";

    private readonly DotNetCli _cli = new();

    private static string Built(DotNetProject project, string configuration = Release) =>
        Path.Combine(project.Folder, "bin", configuration, DotNetProject.Framework, "Lib.dll");

    private void RestoreAndBuild(DotNetProject project)
    {
        this._cli.CreateSolution(project.SolutionFile);
        this._cli.AddProjectToSolution(project.SolutionFile, project.ProjectFile);
        this._cli.Restore(project.SolutionFile);
        this._cli.Build(project.SolutionFile, Release);
    }

    [Fact]
    public void CreateSolution_WritesASolutionFileNamedAfterThePath()
    {
        using var project = new DotNetProject();

        this._cli.CreateSolution(project.SolutionFile);

        System.IO.File.Exists(project.SolutionFile).Should().BeTrue();
    }

    [Fact]
    public void AddProjectToSolution_PutsTheProjectInTheSolution()
    {
        using var project = new DotNetProject();
        this._cli.CreateSolution(project.SolutionFile);

        this._cli.AddProjectToSolution(project.SolutionFile, project.ProjectFile);

        System.IO.File.ReadAllText(project.SolutionFile).Should().Contain("Lib.csproj");
    }

    [Fact]
    public void Restore_WritesTheProjectsAssetsFile()
    {
        using var project = new DotNetProject();

        this._cli.Restore(project.ProjectFile);

        System.IO.File.Exists(Path.Combine(project.Folder, "obj", "project.assets.json")).Should().BeTrue();
    }

    [Fact]
    public void Build_ProducesTheAssemblyForTheConfigurationAsked()
    {
        using var project = new DotNetProject();
        this._cli.Restore(project.ProjectFile);

        this._cli.Build(project.ProjectFile, Release);

        System.IO.File.Exists(Built(project)).Should().BeTrue();
        System.IO.File.Exists(Built(project, "Debug")).Should().BeFalse("only the configuration asked for is built");
    }

    [Fact]
    public void Build_EmbedsTheDebugSymbolsInTheAssembly()
    {
        using var project = new DotNetProject();
        this._cli.Restore(project.ProjectFile);

        this._cli.Build(project.ProjectFile, Release);

        System.IO.File.Exists(Path.ChangeExtension(Built(project), ".pdb")).Should().BeFalse("symbols are embedded, not written beside the assembly");
    }

    [Fact]
    public void Build_WithoutARestore_Fails()
    {
        using var project = new DotNetProject();

        var build = () => this._cli.Build(project.ProjectFile, Release);

        build.Should().Throw<ProcessException>("the build never restores, that is Restore's job");
    }

    [Fact]
    public void Pack_WritesThePackageAtTheProjectsVersionToTheOutputDirectory()
    {
        using var project = new DotNetProject();
        this.RestoreAndBuild(project);

        this._cli.Pack([new DotnetPack { ProjectFile = project.ProjectFile, Name = "Lib" }], project.Output, Release);

        Directory.GetFiles(project.Output).Select(Path.GetFileName).Should().Equal("Lib.1.2.3.nupkg");
    }

    [Fact]
    public void Pack_WithoutABuild_Fails()
    {
        using var project = new DotNetProject();
        this._cli.Restore(project.ProjectFile);

        var pack = () => this._cli.Pack([new DotnetPack { ProjectFile = project.ProjectFile, Name = "Lib" }], project.Output, Release);

        pack.Should().Throw<ProcessException>("packing uses what was built, it never builds");
    }

    [Fact]
    public void Publish_WritesThePublishedAssembly()
    {
        using var project = new DotNetProject();
        this.RestoreAndBuild(project);

        this._cli.Publish(
            [new DotnetPublish { ProjectFile = project.ProjectFile, SelfContained = false, TargetFramework = DotNetProject.Framework }],
            Release);

        System.IO.File.Exists(Path.Combine(project.Folder, "bin", Release, DotNetProject.Framework, "publish", "Lib.dll")).Should().BeTrue();
    }

    [Fact]
    public void Format_Verifying_ReportsAConformingSolutionAsClean()
    {
        using var project = new DotNetProject();
        this.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeTrue();
    }

    [Fact]
    public void Format_Verifying_ReportsBadWhitespaceAsNotClean_AndChangesNothing()
    {
        const string source = "namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n";
        using var project = new DotNetProject(source);
        this.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeFalse();

        System.IO.File.ReadAllText(project.Folder / "Class1.cs").Should().Be(source);
    }

    [Fact]
    public void Format_ApplyingFixes_RewritesTheFileSoItThenVerifies()
    {
        using var project = new DotNetProject("namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n");
        this.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: false).Should().BeTrue();

        System.IO.File.ReadAllText(project.Folder / "Class1.cs").Should().Contain("    public int Value;");
        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeTrue();
    }

    [Fact]
    public void Format_Verifying_ChecksTheStyleRulesToo()
    {
        using var project = new DotNetProject("namespace Lib\n{\n    public class Class1\n    {\n    }\n}\n");
        project.Write(".editorconfig", "root = true\n\n[*.cs]\ncsharp_style_namespace_declarations = file_scoped:warning\n");
        this.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeFalse("a block-scoped namespace breaks the file-scoped rule");
    }
}
