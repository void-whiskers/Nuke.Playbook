using System.IO.Abstractions;
using System.Text;
using Nuke.Common.IO;

namespace Nuke.Playbook.File.Content;

public class FileContentBuilder
{
    private readonly StringBuilder _builder;

    internal FileContentBuilder(StringBuilder builder)
    {
        this._builder = builder;
    }

    public FileContentBuilder Append(string? line = null)
    {
        this._builder.Append(line ?? string.Empty);
        return this;
    }

    public FileContentBuilder AppendLine(string? line = null)
    {
        this._builder.Append(line ?? string.Empty).Append("\r\n");
        return this;
    }

    public void WriteToDisk(IFileSystem fileSystem, AbsolutePath filepath, Encoding? encoding = null)
    {
        ArgumentNullException.ThrowIfNull(filepath);
        ArgumentNullException.ThrowIfNull(fileSystem);
        fileSystem.CreateParentDirectory(filepath);
        fileSystem.File.WriteAllText(filepath, this._builder.ToString().TrimEnd(), encoding ?? Encoding.UTF8);
    }

    public static FileContentBuilder Empty() => string.Empty.AsFileContents();
}
