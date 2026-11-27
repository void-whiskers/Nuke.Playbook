using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Nuget;

/// <summary>
/// One package to promote from its currently-published RC version (<see cref="VersionSet.VersionAtBuildTime"/>)
/// to its release version (that same version run through <see cref="Nuke.Playbook.Versioning.Version.ReleaseVersion"/>) - see
/// <see cref="INugetService{TFeed}.PromoteLibrariesAsync"/>. <see cref="Artifact"/>'s <see cref="IBuildArtifact.NativeFullName"/>
/// is used as the package id against the feed, so it works for both a plain library package (id == component
/// name) and an Octopus deployment package (id == "{component name}.Deployment").
/// </summary>
public class LibraryPromotion
{
    public required IBuildArtifact Artifact { get; init; }
    public required VersionSet Versions { get; init; }
}
