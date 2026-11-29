using System.IO.Abstractions;
using System.Text;
using Nuke.Common.IO;

namespace Nuke.Playbook.File.Content;

public static class FileContentExtensions
{
    public static FileContentBuilder AppendToContent(
        this AbsolutePath filepath,
        IFileSystem fileSystem,
        Encoding? encoding = null
    )
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return new(new StringBuilder(encoding == null ? fileSystem.File.ReadAllText(filepath) : fileSystem.File.ReadAllText(filepath, encoding)));
    }

    public static FileContentBuilder AsFileContents(this string initialContent) =>
        new(new StringBuilder(initialContent));

    public static FileContentBuilder ConditionalAppendLine(
        this FileContentBuilder builder,
        Func<bool> condition,
        params string[] line
    )
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(builder);
        if (condition())
        {
            foreach (var l in line)
            {
                builder.AppendLine(l);
            }
            return builder;
        }

        return builder;
    }
}
