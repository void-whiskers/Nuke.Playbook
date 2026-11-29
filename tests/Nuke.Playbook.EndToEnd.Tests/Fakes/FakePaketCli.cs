using System.Collections.Generic;
using System.IO.Abstractions;
using Nuke.Common.IO;
using Nuke.Playbook.Paket.Cli;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Tests.Fakes;

/// <summary>
/// Records what would have been sent to paket pack, rather than shelling out, and leaves an empty .nupkg for each package
/// it was told to produce where paket would have, so the steps after packing find something to push.
/// </summary>
internal sealed class FakePaketCli : IPaketCli
{
    private readonly IFileSystem _fileSystem;
    private readonly List<(string Id, string Version)> _produced = [];

    public FakePaketCli(IFileSystem fileSystem)
    {
        this._fileSystem = fileSystem;
    }

    public List<(AbsolutePath PackageDirectory, string? Configuration, IReadOnlyDictionary<string, string> SpecificVersions)> Packs { get; } = [];

    public void Pack(AbsolutePath packageDirectory, string? configuration, IReadOnlyDictionary<string, string> specificVersions)
    {
        this.Packs.Add((packageDirectory, configuration, specificVersions));
        FakeLog.Did("paket", $"pack to {packageDirectory.Name}{(string.IsNullOrEmpty(configuration) ? string.Empty : $" ({configuration})")}");

        this._fileSystem.Directory.CreateDirectory(packageDirectory);
        foreach (var (id, version) in this._produced)
        {
            this._fileSystem.File.WriteAllText(packageDirectory / $"{id}.{version}.nupkg", string.Empty);
        }
    }

    /// <summary>Paket will pack this package (from a paket template) the next time it runs.</summary>
    public FakePaketCli Produces(string id, string version)
    {
        this._produced.Add((id, version));
        return this;
    }
}
