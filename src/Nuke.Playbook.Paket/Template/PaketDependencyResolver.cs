using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Paket.Template;

/// <summary>
/// Pure resolution of the bare package ids in a paket template's dependencies (the [paket] dependencies in a
/// meta file, plus anything added through IPaketTemplateBuilder.WithDeps). A package built from this repo takes
/// a keep-major range from the version this build calculated for it (at least that version, below the next major);
/// anything else takes paket's LOCKEDVERSION, so paket.lock decides.
/// An entry that already carries a version constraint is the author's explicit choice and is left alone.
/// </summary>
internal static class PaketDependencyResolver
{
    public const string LockedVersion = "LOCKEDVERSION";

    public static IReadOnlyCollection<string> Resolve(IEnumerable<string> dependencies, IReadOnlyDictionary<string, Version> repoVersions) =>
        dependencies.Select(dependency => Resolve(dependency, repoVersions)).ToArray();

    private static string Resolve(string dependency, IReadOnlyDictionary<string, Version> repoVersions)
    {
        var id = dependency.Trim();

        if (id.Length == 0 || id.Any(char.IsWhiteSpace))
        {
            return dependency;
        }

        return repoVersions.TryGetValue(id, out var version)
            ? $"{id} >= {version} < {version.Major + 1}.0.0"
            : $"{id} {LockedVersion}";
    }
}
