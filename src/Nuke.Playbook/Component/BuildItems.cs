using System.Collections.Immutable;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.Meta;
using Serilog;

namespace Nuke.Playbook.Component;

public static class BuildItems
{
    internal static async Task<ImmutableArray<BuildItem>> CreateBuildItemsAsync(this IReadOnlyCollection<ParsedMetaFile> metaFiles, IBuildComponentRegistry componentRegistry)
    {
        var contexts = new List<BuildActionsContext>();
        foreach (var metaFile in metaFiles)
        {
            var metaFileContext = new MetaFileContext
            {
                File = metaFile,
            };

            foreach (var component in componentRegistry.Components<IBuildComponent>())
            {
                component.CreateActions(metaFileContext);
            }

            // a meta file that no plugin made anything of, and none complained about, is a mistake - most likely a typo in
            // 'contents', or a plugin missing from the build definition - not something to carry on past quietly
            if (!metaFileContext.HasActions && !metaFileContext.HasErrors)
            {
                metaFileContext.AddError(DescribeUnrecognised(metaFile));
            }

            contexts.Add(new BuildActionsContext(metaFileContext));
        }

        var validationContext = new BuildActionValidationContext(contexts);
        foreach (var component in componentRegistry.Components<IValidateActions>())
        {
            await component.ValidateActionsAsync(validationContext).ConfigureAwait(false);
        }

        if (contexts.Count != 0)
        {
            LogSummary(contexts);

            if (contexts.Sum(c => c.Actions.Count) == 0)
            {
                throw new BuildConfigurationException("No build actions produced by any meta files.");
            }

            if (contexts.Sum(c => c.Errors.Count) > 0)
            {
                throw new BuildConfigurationException("Some meta file contents are invalid and produced errors, build cannot continue. Review the build log and address meta file issues.");
            }
        }

        return [.. contexts.Select(c => c.Item)];
    }

    private static void LogSummary(List<BuildActionsContext> contexts)
    {
        Log.Debug("Build items summary");
        foreach (var cxt in contexts.OrderBy(c => c.HasErrors).ThenBy(c => c.Item.Name, StringComparer.Ordinal))
        {
            if (cxt.HasErrors)
            {
                Log.Debug("\t* Build Item with Errors: {ItemName} from file {metaFile}", cxt.Item.Name, cxt.Item.ItemFolder / "build.toml");

                foreach (var error in cxt.Errors)
                {
                    Log.Debug("\t\t- Meta file error: {error}", error);
                }
            }
            else
            {
                Log.Debug("\t- Build Item: {ItemName} from file {metaFile}", cxt.Item.Name, cxt.Item.ItemFolder / "build.toml");
            }

            Log.Debug("\t- Actions:");
            if (cxt.HasActions)
            {
                foreach (var action in cxt.Actions)
                {
                    LogAction(action);
                }
            }
            else
            {
                Log.Debug("\t\t *no actions created*");
            }
        }
    }

    private static void LogAction(IBuildAction action)
    {
        if (action is IDeploymentArtifact ba)
        {
            Log.Debug("\t\t *{actionType} [{artifactName}] Deployment", ba.Type, ba.NativeName);
        }
        else if (action is ILibraryArtifact la)
        {
            Log.Debug("\t\t *{actionType} [{artifactName}] Library", la.Type, la.NativeName);
        }
        else
        {
            Log.Debug("\t\t -{actionType}", action.Type);
        }
    }

    private static string DescribeUnrecognised(ParsedMetaFile metaFile)
    {
        var tables = string.Join(", ", metaFile.Data.Keys.Select(k => $"[{k}]"));
        var contents = metaFile.Data.HasKey("package") && metaFile.Data["package"].HasKey("contents")
            ? metaFile.Data["package"]["contents"].AsString.Value
            : null;

        return $"Nothing in this build recognised this meta file (tables: {(tables.Length == 0 ? "none" : tables)}; package contents: {(contents is null ? "none" : $"'{contents}'")}). " +
               "Check 'contents' names a package kind, and that the plugin for that kind is on the build definition.";
    }

    public static IReadOnlyCollection<VersionedBuildItem<T>> WhereAction<T>(this IReadOnlyCollection<VersionedBuildItem<T>> items, Func<T, bool> predicate) where T : class, IBuildAction
    {
        return items.Select(i => new VersionedBuildItem<T>()
        {
            Actions = i.Actions.Where(predicate).ToArray(),
            Name = i.Name,
            Version = i.Version,
            ItemFolder = i.ItemFolder
        }).ToArray();
    }
}
