using System.Globalization;
using Nuke.Common.IO;

namespace Nuke.Playbook.Scanning;

/// <summary>
/// Where the build keeps what the image scanners reported: <c>&lt;temp&gt;/scans/&lt;image&gt;.&lt;scanner&gt;.json</c>. The folder is what a CI workflow keeps as the
/// build's artifacts, so that the whole of a report is there when a check or a comment shows only part of it.
/// </summary>
public static class ScanFiles
{
    public static AbsolutePath Directory(AbsolutePath tempDir)
    {
        ArgumentNullException.ThrowIfNull(tempDir);
        return tempDir / "scans";
    }

    /// <summary>The file for one image's report by one scanner. An image name is not a valid file name (<c>registry/org/name:tag</c>), so those characters are replaced.</summary>
    public static AbsolutePath For(AbsolutePath tempDir, string scanner, string image)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scanner);
        ArgumentException.ThrowIfNullOrWhiteSpace(image);
        var invalid = System.IO.Path.GetInvalidFileNameChars().Concat(['/', '\\', ':']).ToHashSet();
        string Safe(string value) => string.Concat(value.Select(c => invalid.Contains(c) ? '_' : c));
        return Directory(tempDir) / string.Create(CultureInfo.InvariantCulture, $"{Safe(image)}.{Safe(scanner)}.json");
    }
}
