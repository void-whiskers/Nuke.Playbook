using Nuke.Playbook.Extension;

namespace Nuke.Playbook.Sbom;

/// <summary>
/// A build that has this is where the software bills of materials package goes (Octopus, as a deployment artifact). A build without one pushes it to a feed of its own, which
/// the Nuget plugin takes settings for.
/// </summary>
public interface ISbomDestination : IBase
{
}
