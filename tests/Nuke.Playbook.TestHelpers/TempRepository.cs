using System;
using System.IO;
using System.IO.Abstractions;
using Nuke.Common.IO;

namespace Nuke.Playbook.TestHelpers;

/// <summary>A real temporary directory to build a test repository in, loaded from embedded fixtures; deleted on dispose.</summary>
public sealed class TempRepository : IDisposable
{
    public TempRepository()
    {
        this.Root = (AbsolutePath)Directory.CreateTempSubdirectory("playbook-tests-").FullName;
    }

    public AbsolutePath Root { get; }

    public IFileSystem FileSystem { get; } = new FileSystem();

    public void Dispose()
    {
        if (Directory.Exists(this.Root))
        {
            Directory.Delete(this.Root, recursive: true);
        }
    }

    /// <summary>Adds the files of an embedded fixture, under <paramref name="into"/> (relative to the root) if given.</summary>
    public TempRepository Fixture(string name, string into = "")
    {
        foreach (var (path, content) in EmbeddedFixture.Files(name))
        {
            this.With(Path.Combine(into, path), content);
        }

        return this;
    }

    /// <summary>Adds a file, creating its folders (replacing it if it is already there).</summary>
    public TempRepository With(string path, string content = "")
    {
        var full = this.Root / path;
        Directory.CreateDirectory(full.Parent);
        System.IO.File.WriteAllText(full, content);
        return this;
    }

    /// <summary>Changes a file that is already there.</summary>
    public TempRepository Edit(string path, Func<string, string> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return this.With(path, change(this.Read(path)));
    }

    public string Read(string path) => System.IO.File.ReadAllText(this.Root / path);
}
