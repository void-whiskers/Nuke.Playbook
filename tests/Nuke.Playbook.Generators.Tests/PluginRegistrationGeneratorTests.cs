using System;
using System.Linq;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.DotNet.EntityFramework;
using Nuke.Playbook.Octopus;
using Nuke.Playbook.Postgres;
using Nuke.Playbook.SqlServer;
using Xunit;

namespace Nuke.Playbook.Generators.Tests;

public class PluginRegistrationGeneratorTests
{
    private const string Docker = "IPlaybookPlugin<global::Nuke.Playbook.Docker.IDocker>";
    private const string Nuget = "IPlaybookPlugin<global::Nuke.Playbook.Nuget.INuget>";
    private const string Paket = "IPlaybookPlugin<global::Nuke.Playbook.Paket.IPaket>";
    private const string Sql = "IPlaybookPlugin<global::Nuke.Playbook.Sql.ISql>";
    private const string DotNet = "IPlaybookPlugin<global::Nuke.Playbook.DotNet.IDotNet>";
    private const string EntityFramework = "IPlaybookPlugin<global::Nuke.Playbook.DotNet.EntityFramework.IEntityFramework>";

    [Fact]
    public void BuildWithAPlugin_RegistersItsWholeInheritanceChain_BaseInterfacesFirst()
    {
        var (result, _) = Run("""
            namespace Sample;
            partial class MyBuild : Nuke.Playbook.Playbook, Nuke.Playbook.DotNet.IDotNet { }
            """);

        var source = result.GeneratedTrees.Should().ContainSingle().Which.ToString();

        // Docker and Nuget have nothing to inherit so go first (by name), then Paket (after Nuget), then DotNet
        IndexesOf(source, Docker, Nuget, Paket, DotNet).Should().BeInAscendingOrder();
    }

    [Fact]
    public void BuildWithDiamondInheritance_RegistersEachPluginOnceAfterEverythingItInherits()
    {
        var (result, _) = Run("""
            partial class MyBuild : Nuke.Playbook.Playbook, Nuke.Playbook.DotNet.EntityFramework.IEntityFramework { }
            """);

        var source = result.GeneratedTrees.Should().ContainSingle().Which.ToString();

        // EntityFramework reaches Docker through both DotNet and Sql
        source.Split(Docker).Should().HaveCount(2);
        IndexesOf(source, Docker, Nuget, Paket, DotNet, EntityFramework).Should().BeInAscendingOrder();
        IndexesOf(source, Docker, Sql, EntityFramework).Should().BeInAscendingOrder();
    }

    [Fact]
    public void BuildWithEveryPlugin_GeneratesCodeThatCompilesWithoutDefaultInterfaceClashes()
    {
        var (result, output) = Run("""
            partial class MyBuild : Nuke.Playbook.Playbook,
                Nuke.Playbook.DotNet.IDotNet, Nuke.Playbook.Docker.IDocker, Nuke.Playbook.Paket.IPaket,
                Nuke.Playbook.SqlServer.ISqlServer, Nuke.Playbook.Postgres.IPostgres,
                Nuke.Playbook.DotNet.EntityFramework.IEntityFramework, Nuke.Playbook.Octopus.IOctopusDeployment { }
            """);

        result.Diagnostics.Should().BeEmpty();
        output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public void NestedAndGenericPartialTypes_AreWrappedInTheirContainers()
    {
        var (result, output) = Run("""
            namespace Sample
            {
                static partial class Outer
                {
                    internal partial class MyBuild : Nuke.Playbook.Playbook, Nuke.Playbook.Nuget.INuget { }
                }
            }
            """);

        result.Diagnostics.Should().BeEmpty();
        output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public void BuildWithPluginsThatIsNotPartial_ReportsNPB001AndGeneratesNothing()
    {
        var (result, _) = Run("""
            class MyBuild : Nuke.Playbook.Playbook, Nuke.Playbook.Nuget.INuget { }
            """);

        result.GeneratedTrees.Should().BeEmpty();
        result.Diagnostics.Should().ContainSingle().Which.Id.Should().Be("NPB001");
    }

    [Fact]
    public void BuildWithNoPlugins_GeneratesNothingAndDoesNotRequirePartial()
    {
        var (result, _) = Run("""
            class MyBuild : Nuke.Playbook.Playbook { }
            """);

        result.GeneratedTrees.Should().BeEmpty();
        result.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void DerivedBuildAddingNoPlugins_GeneratesNothingForTheDerivedClass()
    {
        var (result, _) = Run("""
            partial class BaseBuild : Nuke.Playbook.Playbook, Nuke.Playbook.Nuget.INuget { }
            class DerivedBuild : BaseBuild { }
            """);

        result.GeneratedTrees.Should().ContainSingle().Which.FilePath.Should().Contain("BaseBuild");
        result.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void ClassNotDerivedFromPlaybook_IsIgnored()
    {
        var (result, _) = Run("""
            class NotABuild : Nuke.Playbook.Nuget.INuget { }
            """);

        result.GeneratedTrees.Should().BeEmpty();
        result.Diagnostics.Should().BeEmpty();
    }

    private static int[] IndexesOf(string source, params string[] markers) =>
        markers.Select(m => source.IndexOf($"<{m}>", StringComparison.Ordinal) is var i && i >= 0
            ? i
            : source.IndexOf(m, StringComparison.Ordinal)).ToArray();

    private static (GeneratorDriverRunResult Result, Compilation Output) Run(string source)
    {
        // pins the plugin assemblies so they're loaded before AppDomain is scanned for references
        Type[] plugins = [typeof(IDotNet), typeof(IEntityFramework), typeof(IOctopusDeployment), typeof(IPostgres), typeof(ISqlServer), typeof(Playbook)];

        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Concat(plugins.Select(t => t.Assembly))
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .DistinctBy(a => a.Location, StringComparer.Ordinal)
            .Select(a => MetadataReference.CreateFromFile(a.Location));

        var compilation = CSharpCompilation.Create("GeneratorTests",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PluginRegistrationGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        return (driver.GetRunResult(), output);
    }
}
