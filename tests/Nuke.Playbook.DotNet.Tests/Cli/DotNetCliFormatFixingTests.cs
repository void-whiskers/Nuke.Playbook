using AwesomeAssertions;
using Nuke.Playbook.DotNet.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

// Contract tests of Format when it applies fixes, against the real dotnet (see DotNetCliTests). A class of their own so they run beside the
// other format tests (see DotNetCliFormatVerifyingTests).
public class DotNetCliFormatFixingTests
{
    private readonly DotNetCli _cli = new();

    [Fact]
    public void Format_ApplyingFixes_RewritesTheFileSoItThenVerifies()
    {
        using var project = new DotNetProject("namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n");
        this._cli.RestoreAndBuild(project);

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
        this._cli.RestoreAndBuild(project);

        this._cli.Format(project.SolutionFile, verifyOnly: false).Should().BeFalse("a field named against the rule cannot be fixed by the formatter");
    }
}
