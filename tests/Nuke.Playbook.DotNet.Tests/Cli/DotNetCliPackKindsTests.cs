using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

// Contract tests: the kinds of package that are set up in the project file rather than by the build (a dotnet tool, an analyser), packed by the real
// `dotnet pack` the way DotNetCli packs them: with --no-build, over a build that embeds its symbols.
public class DotNetCliPackKindsTests
{
    private const string Release = "Release";

    private readonly DotNetCli _cli = new();

    private string[] PackedEntries(DotNetProject project)
    {
        this._cli.Restore(project.ProjectFile);
        this._cli.Build(project.ProjectFile, Release);

        this._cli.Pack([new DotnetPack { ProjectFile = project.ProjectFile, Name = "Lib" }], project.Output, Release);

        using var archive = ZipFile.OpenRead(Path.Combine(project.Output, "Lib.1.2.3.nupkg"));
        return archive.Entries.Select(e => e.FullName).ToArray();
    }

    [Fact]
    public void Pack_ADotnetTool_PutsTheToolInTheToolsFolderOfThePackage()
    {
        using var project = new DotNetProject(
            "namespace Lib;\n\ninternal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n",
            properties: "<OutputType>Exe</OutputType><PackAsTool>true</PackAsTool><ToolCommandName>lib</ToolCommandName>");

        var entries = this.PackedEntries(project);

        entries.Should().Contain($"tools/{DotNetProject.Framework}/any/DotnetToolSettings.xml");
        entries.Should().Contain($"tools/{DotNetProject.Framework}/any/Lib.dll");
    }

    [Fact]
    public void Pack_AnAnalyser_PutsItsAssemblyInTheAnalyzersFolderAndNotInTheLibFolder()
    {
        using var project = new DotNetProject(
            properties: "<IncludeBuildOutput>false</IncludeBuildOutput><SuppressDependenciesWhenPacking>true</SuppressDependenciesWhenPacking>",
            items: "<None Include=\"$(TargetPath)\" Pack=\"true\" PackagePath=\"analyzers/dotnet/cs\" Visible=\"false\" />");

        var entries = this.PackedEntries(project);

        entries.Should().Contain("analyzers/dotnet/cs/Lib.dll");
        entries.Should().NotContain(entry => entry.StartsWith("lib/", StringComparison.Ordinal), "an analyser's assembly is not for the consumer to reference");
    }
}
