using AwesomeAssertions;
using Nuke.Playbook.DotNet.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

// Contract tests of Format when it only checks, against the real dotnet (see DotNetCliTests). Each run of the formatter takes 10-25s, so the format tests are
// split over classes: xUnit runs the tests of a class one after another, and the classes beside each other.
public class DotNetCliFormatVerifyingTests
{
    private readonly DotNetCli _cli = new();

    [Fact]
    public void Format_Verifying_ReportsAConformingSolutionAsClean()
    {
        using var project = new DotNetProject();
        this._cli.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeTrue();
    }

    [Fact]
    public void Format_Verifying_ReportsBadWhitespaceAsNotClean_AndChangesNothing()
    {
        const string source = "namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n";
        using var project = new DotNetProject(source);
        this._cli.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeFalse();

        System.IO.File.ReadAllText(project.Folder / "Class1.cs").Should().Be(source);
    }

    [Fact]
    public void Format_Verifying_ChecksTheStyleRulesToo()
    {
        using var project = new DotNetProject("namespace Lib\n{\n    public class Class1\n    {\n    }\n}\n");
        project.Write(".editorconfig", "root = true\n\n[*.cs]\ncsharp_style_namespace_declarations = file_scoped:warning\n");
        this._cli.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: true).Should().BeFalse("a block-scoped namespace breaks the file-scoped rule");
    }
}
