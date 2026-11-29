using Nuke.Common.IO;

namespace Nuke.Playbook.Nuget;

/// <summary>
/// Promotes NuGet packages already published at an RC version (by a <c>ReleaseCandidate</c> build) to their real release
/// version without recompiling, downloading them from <typeparamref name="TFeed"/>. Pushing the promoted packages back to the
/// feed is left to the caller entirely - every feed's push mechanics differ enough (dotnet nuget push vs Octopus.Client's
/// BuiltInPackageRepository) that baking a push step in here wouldn't save the caller anything.
/// </summary>
public interface INugetService<TFeed>
{
    /// <summary>
    /// Downloads each package's .nupkg at its current RC version into <paramref name="workingDirectory"/>, then rewrites the
    /// &lt;version&gt; in its nuspec - and any &lt;dependency&gt; on another package that's also being promoted - to the release
    /// version. Returns the path to each rewritten .nupkg, ready for the caller to push, or null when nothing needed promoting.
    /// Packages with no RC version to promote (nothing changed this cycle) are skipped. <paramref name="workingDirectory"/> is
    /// cleaned first, so callers running several promotions side by side (e.g. one per Octopus space) should each pass their own.
    /// </summary>
    Task<AbsolutePath?> PromoteLibrariesAsync(AbsolutePath workingDirectory, params LibraryPromotion[] packages);
}
