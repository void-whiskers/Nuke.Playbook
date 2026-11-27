
using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.DotNet.Internal.AssemblyInfo;

[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Public API")]
internal sealed class AssemblyInfoSettings
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Identifier { get; init; }
    public string? Product { get; init; }
    public string? Copyright { get; init; }
    public string? Trademark { get; init; }
    public string? Version { get; init; }
    public string? FileVersion { get; init; }
    public string? InformationalVersion { get; init; }
    public bool? ComVisible { get; init; }
    public bool? ClsCompliant { get; init; }
    public string? Company { get; init; }
    public ICollection<string>? InternalsVisibleTo { get; init; }
    public string? Configuration { get; init; }
    public ICollection<AssemblyInfoCustomAttributeData>? CustomAttributes { get; init; }
    public ICollection<AssemblyInfoMetadataAttributeData>? MetaDataAttributes { get; init; }
}
