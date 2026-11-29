using Octopus.Client.Model;

namespace Nuke.Playbook.Octopus.Internal;

// pure decisions over what a project's deployment process needs and what the build produces - no state, so it stays static.
internal static class OctopusReleaseValidation
{
    /// <summary>
    /// The packages the deployment process needs that this build does not produce. A release names a version for every package in the
    /// process and the build only has versions for its own, so creating the release would fail. A package whose id or feed is a
    /// variable cannot be resolved until deployment, so it cannot be matched and is left alone.
    /// </summary>
    public static IReadOnlyCollection<string> MissingPackages(string project, string channel, IEnumerable<ReleaseTemplatePackage> needed, IReadOnlyCollection<string> produced) =>
        needed
            .Where(p => p.IsResolvable && !produced.Contains(p.PackageId, StringComparer.Ordinal))
            .Select(p => (p.PackageId, p.ActionName))
            .Distinct()
            .Select(p => $"Octopus project '{project}' needs package '{p.PackageId}' (step '{p.ActionName}') in channel '{channel}', which this build does not produce, so a release could not be created")
            .ToArray();

    /// <summary>The packages this build produces for the project that its deployment process never uses.</summary>
    public static IReadOnlyCollection<string> UnusedPackages(IEnumerable<ReleaseTemplatePackage> needed, IReadOnlyCollection<string> produced)
    {
        var used = needed.Select(p => p.PackageId).ToHashSet(StringComparer.Ordinal);
        return produced.Where(id => !used.Contains(id)).ToArray();
    }
}
