using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Octopus.Action;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Template;

namespace Nuke.Playbook.Octopus;

public class OctopusComponent : IBuildComponent, IValidateActions
{
    // Octopus's own default Space name - used when [octopus] has no "space" key. Space is looked up by name
    // (not ID) so build.toml can use the same human-readable name shown in the Octopus portal.
    private const string DefaultSpace = "Default";

    // what a deployment package holds beyond the files its meta file lists, relative to the package's folder
    private static readonly string[] _applicationPackageFiles =
    [
        // build output into app folder
        "../bin/*/*/publish ==> app",
    ];

    private static readonly string[] _databasePackageFiles =
    [
        // entire project root contents into content folder
        "../ ==> content",
        // no project files
        "!../*.*proj",
        // no bin folder
        "!../bin/*.*",
        // no config folder
        "!../config/*.*",
        // no obj folder
        "!../obj/*.*",
        // no paket files
        "!../paket.*",
        // no docker files
        "!../*.docker*",
        // no build meta
        "!../build.toml",
        // no .deployment folder
        "!../.deployment/*.*",
    ];

    // null when Octopus is not in use for this build (no server build, no --localOctopus): there are then no credentials to
    // look anything up with, and the meta files are only checked for what they say themselves.
    private readonly IOctopusService? _service;

    public OctopusComponent()
        : this(null)
    {
    }

    internal OctopusComponent(IOctopusService? service)
    {
        this._service = service;
    }

    public virtual void CreateActions(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var octopus = context.File.Data.Get(
            "octopus",
            p => new OctopusMeta
            {
                ProjectNames = p.GetStringList("projects") ?? [],
                Space = p.GetString("space") ?? DefaultSpace,
            });

        if (octopus == null)
        {
            return;
        }

        if (!context.Require(octopus.ProjectNames.Count > 0, "[octopus] needs 'projects'"))
        {
            return;
        }

        foreach (var octopusProject in octopus.ProjectNames.Where(name => !string.IsNullOrEmpty(name)))
        {
            context.AddAction(new OctopusRelease
            {
                ProjectName = octopusProject,
                Space = octopus.Space,
            });
        }

        // check if any components want a deployment package (nuget) for use with octopus
        var deployPackageInfo = context.File.Data.Get("package",
            p => new DeploymentPackageMeta
            {
                Wanted = p.GetBool("deploymentPackage") == true,
                Files = p.GetStringList("deploymentFiles", []) ?? [],
            });
        if (deployPackageInfo is { Wanted: true })
        {
            AddDeploymentPackage(context, octopus.Space, deployPackageInfo.Files);
        }
    }

    /// <summary>
    /// Checks each project the meta files release to against the Octopus server: the space and project exist, the project has the channel
    /// for this kind of build, and its deployment process only needs packages the build items releasing to it produce.
    /// </summary>
    public virtual async Task ValidateActionsAsync(BuildActionValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (this._service == null)
        {
            return;
        }

        var producedByItem = context
            .GetAllActions<BuildAction>(a => a is IDeploymentArtifact)
            .ToLookup(a => a.Context.Item, a => ((IDeploymentArtifact)a.Action).NativeFullName);

        foreach (var project in context.GetAllActions<OctopusRelease>().GroupBy(r => (r.Action.Space, r.Action.ProjectName)))
        {
            var produced = project.SelectMany(r => producedByItem[r.Context.Item]).Distinct(StringComparer.Ordinal).ToArray();
            var problems = await this._service.ValidateReleaseAsync(project.Key.Space, project.Key.ProjectName, produced).ConfigureAwait(false);

            foreach (var release in project)
            {
                foreach (var problem in problems)
                {
                    release.Context.AddError(problem);
                }
            }
        }
    }

    private static void AddDeploymentPackage(MetaFileContext context, string space, IEnumerable<string> files)
    {
        // handle dotnet application deployment packages
        if (context.File.HasTable("dotnet"))
        {
            AddDeploymentPackage(context, space, "Application", files, _applicationPackageFiles);
        }
        else if (context.File.HasTable("sql"))
        {
            // we can't run deployment verification for nuget package based deployments they're a pain in the arse.
            // but we can still pack things up because why not.
            AddDeploymentPackage(context, space, "Database", files, _databasePackageFiles);
        }
        else
        {
            context.AddError("deploymentPackage = true is only supported for [dotnet] and [sql] packages, there is nothing to put in a deployment package here");
        }
    }

    private static void AddDeploymentPackage(MetaFileContext context, string space, string kind, IEnumerable<string> files, IEnumerable<string> defaultFiles)
    {
        var deployPackage = new DeploymentPackage
        {
            Name = context.File.Name,
            Space = space,
        };

        context.AddAction(new PaketFile
        {
            TemplateType = TemplateType.File,
            Author = "Nuke Playbook",
            Description = $"{kind} deployment package containing {context.File.Name}",
            Files = files
                // amend file includes to account for sub path
                .Select(s => s.StartsWith("./", StringComparison.OrdinalIgnoreCase) ? $".{s}" : $"../{s}")
                // add the defaults aware of sub paths
                .Concat(defaultFiles)
                .ToArray(),
            Configuration = (action, builder, version) =>
                PaketFile
                    .DefaultConfiguration(action, builder, version)
                    .WithSubPath(".deployment")
                    .WithName(deployPackage.NativeName),
        });
        context.AddAction(deployPackage);
    }
}
