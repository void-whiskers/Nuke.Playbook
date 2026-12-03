using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Nuke.Common.Tools.DotNet;
using Serilog;

namespace Nuke.Playbook.DotNet.EntityFramework.Cli.Internal;

// Runs the dotnet-ef tool from the repository's tool manifest (.config/dotnet-tools.json), through the dotnet CLI. Nuke's own EntityFrameworkTasks wrapper is not
// used because it only finds the tool as a package download of the running project, never in the manifest.
[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class EntityFrameworkCli : IEntityFrameworkCli
{
    public void Scaffold(ScaffoldRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // logged with the password taken out of the connection string. The tool writes its own progress ("Build started...") to its error stream, which Nuke
        // would log as errors, so both streams are logged as information: a failure is the exit code, and the exception it throws carries the output.
        Log.Information("dotnet {arguments}", Arguments(request with { Connection = Redact(request.Connection) }));
        DotNetTasks.DotNet($"{Arguments(request):r}", logInvocation: false, logOutput: true, logger: (_, text) => Log.Information("{text}", text));
    }

    internal static string Arguments(ScaffoldRequest request)
    {
        var arguments = new List<string>
        {
            "ef dbcontext scaffold",
            Quote(request.Connection),
            Quote(request.Provider),
            "--no-onconfiguring",
            "--force",
            "--use-database-names",
            $"--context {Quote(request.ContextName)}",
            $"--context-namespace {Quote(request.ContextNamespace)}",
            $"--output-dir {Quote(request.ModelsPath)}",
            $"--context-dir {Quote(request.ContextPath)}",
            $"--project {Quote(request.Project)}",
            $"--startup-project {Quote(request.Project)}",
        };

        if (!string.IsNullOrWhiteSpace(request.Configuration))
        {
            arguments.Add($"--configuration {Quote(request.Configuration)}");
        }

        if (request.NoPluralize)
        {
            arguments.Add("--no-pluralize");
        }

        arguments.AddRange(request.Schemas.Select(schema => $"--schema {Quote(schema)}"));

        if (!string.IsNullOrWhiteSpace(request.ModelsNamespace))
        {
            arguments.Add($"--namespace {Quote(request.ModelsNamespace)}");
        }

        return string.Join(' ', arguments);
    }

    // the connection string without its password, whichever of the names the provider uses for it
    internal static string Redact(string connection)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = connection };
        foreach (var key in new[] { "Password", "Pwd" })
        {
            if (builder.ContainsKey(key))
            {
                builder[key] = "***";
            }
        }

        return builder.ConnectionString;
    }

    // every value is quoted, so a connection string with a space or a semicolon in it reaches the tool as one argument
    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
