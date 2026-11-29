using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.DotNet.EntityFramework.Component;
using Nuke.Playbook.DotNet.Meta;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Sql.Action;
using Serilog;

namespace Nuke.Playbook.DotNet.EntityFramework;

public sealed class EntityFrameworkComponent : IVersionActions, IValidateActions
{
    private readonly IFileSystem _fileSystem;

    public EntityFrameworkComponent(IFileSystem fileSystem)
    {
        this._fileSystem = fileSystem;
    }

    public Task ValidateActionsAsync(BuildActionValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var generationsMissingDatabases = context
            // any context generations
            .GetAllActions<ContextGeneration>()
            // left join to db verifications the repo based on item name
            .LeftJoin(context.GetAllActions<GrateDatabaseVerification>(),
                a => a.Action.DatabaseName,
                b => b.Context.Item.Name,
                (a, b) => new { Generation = a, Database = b })
            // where we cannot find the database
            .Where(awb => awb.Database == null)
            .ToArray();

        foreach (var generationMissingDatabase in generationsMissingDatabases)
        {
            generationMissingDatabase.Generation.Context.AddError($"EF Context Generation '{generationMissingDatabase.Generation.Context.Item.Name}' cannot find database '{generationMissingDatabase.Generation.Action.DatabaseName}' in this repository.");
        }

        return Task.CompletedTask;
    }

    public void CreateActions(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ef = ReadEntityFramework(context);
        if (ef == null || !context.File.HasTable("dotnet"))
        {
            return;
        }

        var dotnetPublishInfo = context.GetDotnetPublishInfo();
        var projectFile = context.GetProjectFile(this._fileSystem);

        Validate(context, ef, projectFile, dotnetPublishInfo);
        if (context.HasErrors || projectFile == null || ef.DatabaseName == null || ef.ContextName == null || ef.ContextFolder == null || dotnetPublishInfo.TargetFramework == null)
        {
            return;
        }

        context.AddAction(new ContextGeneration
        {
            ProjectFile = projectFile,
            DatabaseName = ef.DatabaseName,
            ContextName = ef.ContextName,
            ContextPath = ef.ContextFolder,
            ModelsPath = ef.ModelsFolder,
            Schemas = ef.Schemas,
            ModelsNamespace = ef.ModelsNamespace,
            Framework = dotnetPublishInfo.TargetFramework,
            ContextNamespace = ef.ContextNamespace,
            NoPlural = !ef.Plural,
        });
    }

    public void ApplyVersioning(BuildVersioningContext context, bool secondPass = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        // only needs first pass, dotnet needs to pick up the changed compilation and re-calculate what changes
        if (!secondPass)
        {
            // if there are databases referenced by any ef context generation add them to the changed list
            var contextsToRegenerate = context.BaseVersions
                .Where(b => b.HasAction<ContextGeneration>())
                .SelectMany(b => b.ExtractActions<ContextGeneration>().Select(c => new { Builditem = b, ContextGeneration = c }))
                .Where(cg => context.Changes.Any(d => string.Equals(d.Name, cg.ContextGeneration.DatabaseName, StringComparison.Ordinal)))
                .ToArray();

            foreach (var contextGeneration in contextsToRegenerate)
            {
                if (context.MarkVersioned(contextGeneration.Builditem))
                {
                    Log.Information("Context Generation for '{gen}' added to versioning list as database '{database}' it relies on has pending changes", contextGeneration.Builditem.Name, contextGeneration.ContextGeneration.DatabaseName);
                }
            }
        }
    }

    private static EntityFrameworkMeta? ReadEntityFramework(MetaFileContext context) =>
        context.File.Data.Get("ef", n => new EntityFrameworkMeta
        {
            DatabaseName = n.GetString("databaseName"),
            ContextFolder = n.GetString("contextFolder"),
            ContextName = n.GetString("contextName"),
            ModelsFolder = n.GetString("modelsFolder"),
            ModelsNamespace = n.GetString("modelsNamespace"),
            Schemas = n.GetStringList("schemas") ?? [],
            ContextNamespace = n.GetString("contextNamespace"),
            Plural = n.GetBool("pluralise") ?? false,
        });

    // every problem is reported, not just the first
    private static void Validate(MetaFileContext context, EntityFrameworkMeta ef, AbsolutePath? projectFile, DotnetPublishInfo dotnetPublishInfo)
    {
        context.Require(!string.IsNullOrWhiteSpace(ef.DatabaseName), "'databaseName' is required when using [ef]");
        context.Require(!string.IsNullOrWhiteSpace(ef.ContextFolder), "'contextFolder' is required when using [ef]");
        context.Require(!string.IsNullOrWhiteSpace(ef.ContextName), "'contextName' is required when using [ef]");
        context.Require(ef.Schemas.Count > 0, "'schemas' is required with at least one value when using [ef]");
        context.Require(projectFile != null, $"[dotnet] needs a .csproj or .fsproj or .vbproj, could not find next to the meta file. Expected: '{context.File.Name}.*proj'");
        context.Require(!string.IsNullOrWhiteSpace(dotnetPublishInfo.TargetFramework), "[dotnet]targetFramework is required when using [ef]");
    }
}
