using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.DotNet.EntityFramework.Cli;
using Nuke.Playbook.DotNet.EntityFramework.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.DotNet.EntityFramework.Tests.Cli;

// The command line EntityFrameworkCli hands to `dotnet ef`; the contract tests run the real tool, these pin what each request option turns into.
public class EntityFrameworkCliArgumentsTests
{
    private static ScaffoldRequest Request(
        string connection = "Host=localhost;Database=app",
        string? configuration = null,
        bool noPluralize = false,
        string[]? schemas = null,
        string? modelsNamespace = null) =>
        new()
        {
            Connection = connection,
            Provider = "Npgsql.EntityFrameworkCore.PostgreSQL",
            Configuration = configuration,
            NoPluralize = noPluralize,
            ContextName = "AppContext",
            Schemas = schemas ?? ["public"],
            ContextNamespace = "Demo.Data",
            ModelsPath = (AbsolutePath)"/repo/src/Demo/Models",
            ContextPath = (AbsolutePath)"/repo/src/Demo/Data",
            Project = (AbsolutePath)"/repo/src/Demo/Demo.csproj",
            ModelsNamespace = modelsNamespace,
        };

    [Fact]
    public void ARequest_BecomesAnEfDbContextScaffoldWithTheFixedOptionsAndEveryPath()
    {
        EntityFrameworkCli.Arguments(Request()).Should().Be(
            "ef dbcontext scaffold \"Host=localhost;Database=app\" \"Npgsql.EntityFrameworkCore.PostgreSQL\" " +
            "--no-onconfiguring --force --use-database-names --context \"AppContext\" --context-namespace \"Demo.Data\" " +
            "--output-dir \"/repo/src/Demo/Models\" --context-dir \"/repo/src/Demo/Data\" " +
            "--project \"/repo/src/Demo/Demo.csproj\" --startup-project \"/repo/src/Demo/Demo.csproj\" --schema \"public\"");
    }

    [Fact]
    public void AConnectionStringWithASpaceAndSemicolons_IsOneQuotedArgument()
    {
        var arguments = EntityFrameworkCli.Arguments(Request(connection: "Host=h;Password=pass word;Database=d"));

        arguments.Should().Contain("scaffold \"Host=h;Password=pass word;Database=d\" \"Npgsql");
    }

    [Fact]
    public void AQuoteInAValue_IsEscaped()
    {
        EntityFrameworkCli.Arguments(Request(connection: "Password=a\"b")).Should().Contain("\"Password=a\\\"b\"");
    }

    [Fact]
    public void EachSchema_GetsItsOwnSchemaOption()
    {
        EntityFrameworkCli.Arguments(Request(schemas: ["public", "audit"])).Should().EndWith("--schema \"public\" --schema \"audit\"");
    }

    [Fact]
    public void TheOptionalOptions_AreOnlyThereWhenTheRequestSetsThem()
    {
        var plain = EntityFrameworkCli.Arguments(Request());
        var full = EntityFrameworkCli.Arguments(Request(configuration: "Release", noPluralize: true, modelsNamespace: "Demo.Models"));

        plain.Should().NotContain("--configuration").And.NotContain("--no-pluralize").And.NotContain("--namespace ");
        full.Should().Contain("--configuration \"Release\"").And.Contain("--no-pluralize").And.Contain("--namespace \"Demo.Models\"");
    }
}
