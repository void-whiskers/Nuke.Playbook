using Nuke.Common.IO;

namespace Nuke.Playbook.Paket;

/// <summary>
/// Replaces the mutable static state on PaketContext (Configuration/PackageDirectory/
/// PromotionDirectory) - built once and registered as an instance by IPaket's Register.
/// </summary>
public sealed record PaketSettings
{
    public required string? Configuration { get; init; }
    public required AbsolutePath PackageDirectory { get; init; }
    public required AbsolutePath PromotionDirectory { get; init; }
}
