using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common.IO;
using Tommy;

namespace Nuke.Playbook.Meta;

public abstract record MetaFile
{
    public required AbsolutePath Path { get; init; }

    // a file path always has a parent folder
    public AbsolutePath Directory => this.Path.Parent!;

    [SuppressMessage("Design", "CA1031", Justification = "Any failure reading or parsing a meta file is reported as a failed meta file, not thrown, so the build can list every bad file at once")]
    public static MetaFile Parse(IFileSystem fileSystem, AbsolutePath path)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            using var stream = new MemoryStream(fileSystem.File.ReadAllBytes(path));
            using var reader = new StreamReader(stream);
            var table = TOML.Parse(reader);
            return new ParsedMetaFile { Data = table, Path = path, Name = path.Parent!.Name }; // a file path always has a parent folder
        }
        catch (Exception e)
        {
            return new FailedMetaFile { Message = e.Message, Path = path };
        }
    }
};
