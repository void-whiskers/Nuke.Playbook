using System;
using System.Collections.Generic;
using System.Linq;
using Nuke.Common.IO;
using Nuke.Playbook.Nuget.Cli;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// Records what would have been pushed, for asserting on in service tests, rather than actually
/// shelling out.
/// </summary>
public sealed class FakeNugetPushCli : INugetPushCli
{
    public IList<(IReadOnlyCollection<AbsolutePath> Packages, string? Feed, string? Token)> Pushes { get; } = [];

    /// <summary>The content of each package pushed, by file name, as it was when it was pushed (the files themselves are gone when the next build cleans its temp folder).</summary>
    public IDictionary<string, byte[]> Pushed { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    public void Push(IReadOnlyCollection<AbsolutePath> packages, string? feed, string? token)
    {
        ArgumentNullException.ThrowIfNull(packages);
        this.Pushes.Add((packages, feed, token));
        foreach (var package in packages.Where(p => System.IO.File.Exists(p)))
        {
            this.Pushed[package.Name] = System.IO.File.ReadAllBytes(package);
        }

        FakeLog.Did("nuget push", $"{string.Join(", ", packages.Select(p => p.Name))} to {feed}");
    }
}
