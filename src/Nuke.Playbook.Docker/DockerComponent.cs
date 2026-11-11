using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Meta;
using Nuke.Playbook.Extension;
using Nuke.Playbook.Meta;
using Serilog;

namespace Nuke.Playbook.Docker;

public sealed class DockerComponent : IValidateActions, IVersionActions
{
    private readonly IDockerImageResolver _images;

    public DockerComponent(IDockerImageResolver images)
    {
        this._images = images;
    }

    public void CreateActions(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // find any custom docker images and add them to the context
        if (!context.File.HasAllTables("package", "docker"))
        {
            return;
        }

        // contents that are not a docker kind are another plugin's (an executable or a database carries a [docker] table too) -
        // nothing to do here. A meta file that nothing recognises at all is rejected when the build items are made.
        var package = context.GetPackageInfo<DockerPackageType>();
        if (package.Type is not (DockerPackageType.BaseImage or DockerPackageType.Application))
        {
            return;
        }

        var docker = this._images.Read(context);
        if (docker == null || !context.Require(docker.Files.Count > 0, "Unable to locate suitable docker image"))
        {
            return;
        }

        foreach (var dockerFile in docker.Files)
        {
            context.AddAction<DockerImage>(package.Type == DockerPackageType.BaseImage
                ? this._images.CreateBaseImage(docker, dockerFile)
                : this._images.CreateApplicationImage(docker, dockerFile));
        }
    }

    public Task ValidateActionsAsync(BuildActionValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var appsWithMissingLocalBase = context
            // any app images that have a local base specified
            .GetAllActions<ApplicationImage>(i => !string.IsNullOrWhiteSpace(i.LocalBase))
            // left join to base images in the repo based on native names (docker image names not component names)
            .LeftJoin(context.GetAllActions<BaseImage>(),
                a => a.Action.LocalBase,
                b => b.Action.NativeName,
                (a, b) => new { App = a, Base = b })
            // where we cannot find the base
            .Where(awb => awb.Base == null)
            .ToArray();

        foreach (var appMissingBase in appsWithMissingLocalBase)
        {
            appMissingBase.App.Context.AddError($"App Image '{appMissingBase.App.Action.NativeName}' has a local base image '{appMissingBase.App.Action.LocalBase}', but base image is not found in this repository.");
        }

        return Task.CompletedTask;
    }

    public void ApplyVersioning(BuildVersioningContext context, bool secondPass = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        // only needs first pass
        if (!secondPass)
        {
            // if there are app images dependent on a changed local base add them to the changed list
            var appImagesToBuild = context.BaseVersions
                .Where(b => b.HasAction<ApplicationImage>(a => !string.IsNullOrWhiteSpace(a.LocalBase)))
                .SelectMany(b => b.ExtractActions<ApplicationImage>().Where(a => !string.IsNullOrWhiteSpace(a.LocalBase))
                    .Select(c => new { Builditem = b, AppImage = c }))

                .Where(ai => context.Changes.Any(c => c.HasAction<BaseImage>(bi => string.Equals(bi.NativeName, ai.AppImage.LocalBase, StringComparison.OrdinalIgnoreCase))))
                .ToArray();

            foreach (var appImageToBuild in appImagesToBuild)
            {
                if (context.MarkVersioned(appImageToBuild.Builditem))
                {
                    Log.Information("App Image '{app}' added to versioning list as base image '{base}' it relies on has pending changes", appImageToBuild.AppImage.NativeName, appImageToBuild.AppImage.LocalBase);
                }
            }
        }
    }
}
