#pragma warning disable MA0048 // File name must match type name: a set: the paket file action, its package action and the delegate that configures it are read together
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Paket.Template;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Paket.Action;

public delegate IPaketTemplateBuilder PaketFileConfiguration(PaketFile action, IPaketTemplateBuilder builder, VersionSet version);

public class PaketFile : BuildAction
{
    public override string Type { get; } = nameof(PaketFile);

    public TemplateType TemplateType { get; init; } = TemplateType.File;
    public string? Description { get; init; }
    public string? Author { get; init; }

    public IReadOnlyCollection<string> Options { get; init; } = [];
    public IReadOnlyCollection<string> Dependencies { get; init; } = [];
    public IReadOnlyCollection<string> Files { get; init; } = [];

    public PaketFileConfiguration Configuration { get; init; } = DefaultConfiguration;

    public static PaketFileConfiguration DefaultConfiguration => (action, builder, version) =>
    {
        if (action.TemplateType == TemplateType.File)
        {
            builder.WithVersion(version.VersionAtBuildTime);
        }

        return builder;
    };
}

public class PaketPackage : BuildArtifact, ILibraryArtifact
{
    public override string Type { get; } = nameof(PaketPackage);
    public override string NativeName => this.Name;
    public override string NativeFullName => this.Name;
    public override string FullyQualifiedName => this.Name;
    public override string FriendlyType { get; } = "Nuget Package";
    public override string Emoji { get; } = "📦";
    public override bool HasProjectSbom => true;
}
