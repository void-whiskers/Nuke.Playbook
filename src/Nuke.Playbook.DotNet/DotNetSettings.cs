using Nuke.Common.IO;

namespace Nuke.Playbook.DotNet;

/// <summary>
/// Replaces the immutable-once static state on DotNetContext (Configuration/DotnetTempDirectory/
/// NuGetPackageDirectory/NuGetPromoteDirectory) - built once and registered as an instance by
/// IDotNet's Register. Solution paths are separate
/// (IDotNetSolutionState) since those are only known once DotNetCreateSolutions has run, not at
/// plugin-registration time.
/// </summary>
public sealed record DotNetSettings
{
    public required string Configuration { get; init; }
    public required AbsolutePath DotnetTempDirectory { get; init; }
    public required AbsolutePath NuGetPackageDirectory { get; init; }
    public required AbsolutePath NuGetPromoteDirectory { get; init; }
}
