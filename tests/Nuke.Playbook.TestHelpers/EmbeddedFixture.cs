using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Nuke.Playbook.TestHelpers;

/// <summary>
/// Files for building a test repository, kept as real files under <c>Fixtures/</c> and embedded as resources. A fixture
/// is a folder; the files in it are laid out as they should be in the repository, so <c>Fixtures/Meta/Docker/BaseImage/src/Base/build.toml.fixture</c>
/// is the file <c>src/Base/build.toml</c> of the fixture <c>Meta/Docker/BaseImage</c>.
///
/// Files have their real names, except the kinds that tools scan the whole repository for: those end in <c>.fixture</c>,
/// which is dropped when the fixture is loaded. Without it the repository's own build would find fixture <c>build.toml</c>
/// files and treat them as real packages, and paket would find fixture project files and <c>paket.references</c> and
/// rewrite them.
///
/// A fixture is found in whichever loaded assembly embeds it: this library holds the ones every test library shares (the meta
/// files of each plugin), and each test library embeds the ones only it uses. Fixture names are unique across them.
/// </summary>
public static class EmbeddedFixture
{
    private const string Root = "Fixtures/";
    private const string Suffix = ".fixture";

    /// <summary>The files of a fixture, by path relative to the repository root.</summary>
    public static IReadOnlyDictionary<string, string> Files(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var prefix = $"{Root}{name.Trim('/')}/";

        var resources = All()
            .Where(r => r.Path.StartsWith(prefix, StringComparison.Ordinal))
            .ToArray();

        if (resources.Length == 0)
        {
            var known = All()
                .Select(r => r.Path[Root.Length..])
                .Select(r => string.Join('/', r.Split('/').Take(3)))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);

            throw new InvalidOperationException($"There is no fixture '{name}'. Fixtures start with: {string.Join(", ", known)}");
        }

        return resources.ToDictionary(
            r => r.Path.EndsWith(Suffix, StringComparison.Ordinal) ? r.Path[prefix.Length..^Suffix.Length] : r.Path[prefix.Length..],
            r => Read(r.Assembly, r.Resource), StringComparer.Ordinal);
    }

    // every fixture resource in every assembly loaded right now (the test library running, this one, ...)
    private static IEnumerable<(Assembly Assembly, string Resource, string Path)> All() =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic)
            .SelectMany(a => a.GetManifestResourceNames().Select(resource => (Assembly: a, Resource: resource, Path: resource.Replace('\\', '/'))))
            .Where(r => r.Path.StartsWith(Root, StringComparison.Ordinal));

    private static string Read(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
