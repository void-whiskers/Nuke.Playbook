using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Context;
using Nuke.Playbook.DotNet.EntityFramework.Cli;
using Nuke.Playbook.DotNet.EntityFramework.Component;
using Nuke.Playbook.DotNet.EntityFramework.Files;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.Sql;
using Serilog;

namespace Nuke.Playbook.DotNet.EntityFramework.Internal;


[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class EntityFrameworkService : IEntityFrameworkService
{
    private readonly IBuildContext _buildContext;
    private readonly IEntityFrameworkCli _cli;
    private readonly IFileSystem _fileSystem;
    private readonly DotNetSettings _settings;
    private readonly ISqlService _sqlService;

    public EntityFrameworkService(IBuildContext buildContext, ISqlService sqlService, IEntityFrameworkCli cli, DotNetSettings settings, IFileSystem fileSystem)
    {
        this._buildContext = buildContext;
        this._sqlService = sqlService;
        this._cli = cli;
        this._settings = settings;
        this._fileSystem = fileSystem;
    }

    public async Task ScaffoldAsync()
    {
        var contexts = this._buildContext.BuildItems.OnlyChanged().WithAction<ContextGeneration>()
            .SelectMany(i => i.Actions)
            .ToArray();
        var errors = new List<string>();

        // a context is scaffolded from its database, which is only running if it changed: start the ones that did not
        await this._sqlService.EnsureDatabasesAsync(contexts.Select(c => c.DatabaseName).Distinct(StringComparer.Ordinal).ToArray()).ConfigureAwait(false);

        foreach (var contextGeneration in contexts)
        {
            var error = await this.TryScaffoldAsync(contextGeneration).ConfigureAwait(false);
            if (error != null)
            {
                errors.Add(error);
            }
        }

        if (errors.Count != 0)
        {
            throw new AggregateException(errors.Select(e => new BuildConfigurationException(e)));
        }
    }

    // null when the context was scaffolded, otherwise what is wrong with it
    private async Task<string?> TryScaffoldAsync(ContextGeneration contextGeneration)
    {
        Log.Debug("Attempting to scaffold in {project}", contextGeneration.ProjectFile);

        if (!this._sqlService.TryGetDatabaseByName(contextGeneration.DatabaseName, out var database))
        {
            return $"[{contextGeneration.ProjectFile.Name}] Could not locate a database called '{contextGeneration.DatabaseName}' in the build, have you got the right package name listed?";
        }

        var contextPath = contextGeneration.ProjectFile.Parent / contextGeneration.ContextPath;
        var modelsPath = contextGeneration.ProjectFile.Parent / contextGeneration.ContextPath / "Models";

        // if no models folder, assume sub folder under context
        if (!string.IsNullOrWhiteSpace(contextGeneration.ModelsPath))
        {
            modelsPath = contextGeneration.ProjectFile.Parent / (RelativePath)contextGeneration.ModelsPath;
            // blank namespace override but .. in the models path meaning we're leaving the current project and require a namespace
            if (string.IsNullOrWhiteSpace(contextGeneration.ModelsNamespace) && contextGeneration.ModelsPath.StartsWith("..", StringComparison.InvariantCulture))
            {
                return $"[{contextGeneration.ProjectFile.Name}] modelsPath':'{modelsPath}' is moving away from current project and you must also provide a namespace";
            }
        }

        var schemasInDatabase = await database.GetSchemasAsync().ConfigureAwait(false);
        var unsupportedSchemas = contextGeneration.Schemas.Where(s => !schemasInDatabase.Contains(s, StringComparer.Ordinal)).ToArray();
        if (unsupportedSchemas.Length > 0)
        {
            return $"[{contextGeneration.ProjectFile.Name}] Database [{contextGeneration.DatabaseName}] does not contain missing schemas [{string.Join(',', unsupportedSchemas)}]. It supports the following schemas [{string.Join(',', schemasInDatabase)}]";
        }

        this.RunScaffold(contextGeneration, database, contextPath, modelsPath);
        return null;
    }

    private void RunScaffold(ContextGeneration contextGeneration, IVerifiedDatabase database, AbsolutePath contextPath, AbsolutePath modelsPath)
    {
        if (!this._fileSystem.Directory.Exists(contextPath))
        {
            this._fileSystem.Directory.CreateDirectory(contextPath);
        }

        if (!this._fileSystem.Directory.Exists(modelsPath))
        {
            this._fileSystem.Directory.CreateDirectory(modelsPath);
        }

        Log.Debug("Running scaffolding for {database} in {project}", contextGeneration.DatabaseName,
            contextGeneration.ProjectFile);

        this._cli.Scaffold(new ScaffoldRequest
        {
            Connection = database.ConnectionString,
            Provider = database.EfProviderPackageName,
            Configuration = this._settings.Configuration,
            NoPluralize = contextGeneration.NoPlural,
            ContextName = contextGeneration.ContextName,
            Schemas = contextGeneration.Schemas,
            ContextNamespace = contextGeneration.ContextNamespace ?? $"{contextGeneration.ProjectFile.NameWithoutExtension}.{contextGeneration.ContextPath}",
            ModelsPath = modelsPath,
            ContextPath = contextPath,
            Project = contextGeneration.ProjectFile,
            ModelsNamespace = contextGeneration.ModelsNamespace,
        });

        Log.Debug("Creating .editorconfig to mark generated code as generated.");
        EmbeddedExtensions.WriteToDisk<ScaffoldFiles>(this._fileSystem, "scaffold.editorconfig", contextPath / ".editorconfig", force: true);
        EmbeddedExtensions.WriteToDisk<ScaffoldFiles>(this._fileSystem, "scaffold.editorconfig", modelsPath / ".editorconfig", force: true);
    }
}
