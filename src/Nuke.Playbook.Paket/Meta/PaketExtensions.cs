using Nuke.Playbook.Meta;

namespace Nuke.Playbook.Paket.Meta;

public static class PaketExtensions
{
    public static PaketInfo? GetPaketInfo(this MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.File.Data.HasKey("paket"))
        {
            return context.File.Data.Get(
                "paket",
                p => new PaketInfo
                {
                    Description = p.GetString("description"),
                    Files = p.GetStringList("files") ?? [],
                    Options = p.GetStringList("options") ?? [],
                    Dependencies = p.GetStringList("dependencies") ?? [],
                    Author = p.GetString("author"),

                }
            );
        }

        return null;
    }
}
