using System.IO;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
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
        this._cli.AddProjectsToSolution(project.SolutionFile, [project.ProjectFile]);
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
    public void AddProjectsToSolution_PutsEveryProjectInTheSolution()
    {
        // both paths are under the project's temp directory, whose name has a space in it, so each has to reach dotnet as one argument
        using var project = new DotNetProject();
        var second = project.Folder / ".." / "Second" / "Second.csproj";
        Directory.CreateDirectory(second.Parent);
        System.IO.File.WriteAllText(second, $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{DotNetProject.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        this._cli.CreateSolution(project.SolutionFile);

        this._cli.AddProjectsToSolution(project.SolutionFile, [project.ProjectFile, second]);

        System.IO.File.ReadAllText(project.SolutionFile).Should().Contain("Lib.csproj").And.Contain("Second.csproj");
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
    public void GenerateSbom_OfARestoredProject_WritesACycloneDxDocumentNamedAndVersionedAsAsked()
    {
        using var project = new DotNetProject();
        this._cli.Restore(project.ProjectFile);
        var output = (AbsolutePath)Path.Combine(project.Output.Parent, "sbom", "Lib.cdx.json");

        this._cli.GenerateSbom(project.ProjectFile, output, "Lib", "1.2.3-rc.1", application: false);

        using var document = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(output));
        document.RootElement.GetProperty("bomFormat").GetString().Should().Be("CycloneDX");
        document.RootElement.GetProperty("specVersion").GetString().Should().Be("1.6", "parsers that stop at 1.6 reject the newest the tool writes by default");
        var component = document.RootElement.GetProperty("metadata").GetProperty("component");
        component.GetProperty("name").GetString().Should().Be("Lib");
        component.GetProperty("version").GetString().Should().Be("1.2.3-rc.1");
        component.GetProperty("type").GetString().Should().Be("library");

        // the tools are the list every version of the format has: the viewers in common use read nothing else
        var tools = document.RootElement.GetProperty("metadata").GetProperty("tools");
        tools.ValueKind.Should().Be(System.Text.Json.JsonValueKind.Array);
        tools[0].GetProperty("name").GetString().Should().Contain("CycloneDX");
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

    // the formatter applies what it can and exits 0, saying only in its output that a naming violation cannot be fixed: the build must still not call that clean
    [Fact]
    public void Format_ApplyingFixes_ReportsAViolationWithNoAutomaticFixAsNotClean()
    {
        using var project = new DotNetProject("namespace Lib;\n\npublic class Class1\n{\n    private int value;\n}\n");
        project.Write(
            ".editorconfig",
            "root = true\n\n[*.cs]\n"
            + "dotnet_naming_symbols.private_fields.applicable_kinds = field\n"
            + "dotnet_naming_symbols.private_fields.applicable_accessibilities = private\n"
            + "dotnet_naming_style.underscore.required_prefix = _\n"
            + "dotnet_naming_style.underscore.capitalization = camel_case\n"
            + "dotnet_naming_rule.private_fields_underscore.symbols = private_fields\n"
            + "dotnet_naming_rule.private_fields_underscore.style = underscore\n"
            + "dotnet_naming_rule.private_fields_underscore.severity = warning\n");
        this.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: false).Should().BeFalse("a field named against the rule cannot be fixed by the formatter");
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
