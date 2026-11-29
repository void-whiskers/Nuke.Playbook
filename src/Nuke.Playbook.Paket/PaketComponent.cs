using Nuke.Playbook.Component;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Paket.Action;
using Nuke.Playbook.Paket.Meta;
using Nuke.Playbook.Paket.Template;

namespace Nuke.Playbook.Paket;

public class PaketComponent : IBuildComponent
{
    public virtual void CreateActions(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // find any custom nuget packages
        if (!context.File.HasAllTables("package", "paket"))
        {
            return;
        }

        // contents that are not a paket kind are another plugin's (a library with a [paket] table is packed with paket by the
        // dotnet plugin) - nothing to do here. A meta file that nothing recognises at all is rejected when the build items are made.
        if (context.GetPackageInfo<PaketPackageType>().Type == PaketPackageType.PaketFile)
        {
            AddPaketFileActions(context);
        }
    }

    private static void AddPaketFileActions(MetaFileContext context)
    {
        if (context.GetPaketInfo() is not { } paket)
        {
            return;
        }

        // the first thing missing is the one reported
        if (!context.Require(!string.IsNullOrWhiteSpace(paket.Description), "[paket]Description is required for [package]Type=PaketFile")
            || !context.Require(!string.IsNullOrWhiteSpace(paket.Author), "[paket]Author is required for [package]Type=PaketFile"))
        {
            return;
        }

        context.AddAction(new PaketFile
        {
            Author = paket.Author,
            Description = paket.Description,
            TemplateType = TemplateType.File,
            Dependencies = paket.Dependencies,
            Files = paket.Files,
            Options = paket.Options,
            Configuration = (action, builder, version) =>
                PaketFile
                    .DefaultConfiguration(action, builder, version)
                    .WithVersion(version.VersionAtBuildTime),
        });
        context.AddAction(new PaketPackage
        {
            Name = context.File.Name,
        });
    }
}
