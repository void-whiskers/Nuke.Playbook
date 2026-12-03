using Nuke.Common.IO;

namespace Nuke.Playbook.Sbom;

/// <summary>
/// The package the build collects every software bill of materials into (named in the build definition, versioned with the build), as a file. Where it is
/// pushed and promoted is for the plugin that is its destination (Octopus, or the dedicated feed of the Nuget plugin); making it and changing what is in it
/// is the same for all of them.
/// </summary>
public interface ISbomPackages
{
    /// <summary>The name the build definition gave the package.</summary>
    string PackageId { get; }

    /// <summary>
    /// Packs every bill of materials this build made (under the build's temp directory, see <see cref="SbomFiles"/>) into <c>&lt;PackageId&gt;.&lt;build version&gt;.nupkg</c>,
    /// and returns it. Null when none were made, which is said in the log.
    /// </summary>
    AbsolutePath? Pack();

    /// <summary>
    /// Changes the versions inside the bills of materials of a downloaded candidate package to the versions the release gives, for the package itself and for
    /// everything this release changed, and keeps a copy of each file in the build's temp directory, where the release looks for what to attach.
    /// </summary>
    void PromoteContents(AbsolutePath package);
}
