using System.Globalization;
using Nuke.Common.IO;

namespace Nuke.Playbook.Sbom;

/// <summary>
/// Where the build keeps the software bills of materials it makes: <c>&lt;temp&gt;/sbom/dotnet/&lt;name&gt;.dotnet.cdx.json</c> and <c>&lt;temp&gt;/sbom/docker/&lt;name&gt;.docker.cdx.json</c>.
/// The plugins that make them and the ones that collect or attach them agree on the place here, so none of them needs to know about the others. The kind is
/// in the file name as well as the folder, because the files end up in one flat list (the assets of a release) where a package and an image can share a name.
/// </summary>
public static class SbomFiles
{
    private const string Extension = ".cdx.json";

    /// <summary>
    /// The CycloneDX specification version every bill of materials is written in. The tools default to the newest (1.7 at the time of writing), which parsers and platforms
    /// that stop at 1.6 reject outright; 1.6 is the version nearly everything reads.
    /// </summary>
    public const string SpecVersion = "1.6";

    /// <summary>The pattern that matches every bill of materials, whatever its kind.</summary>
    public const string Pattern = "*" + Extension;

    public static AbsolutePath Directory(AbsolutePath tempDir, SbomKind kind)
    {
        ArgumentNullException.ThrowIfNull(tempDir);
        return tempDir / "sbom" / Name(kind);
    }

    /// <summary>The file for one artifact. A name that is not a valid file name (an image is <c>org/name</c>) has those characters replaced.</summary>
    public static AbsolutePath For(AbsolutePath tempDir, SbomKind kind, string artifactName) => Directory(tempDir, kind) / FileName(artifactName, kind);

    public static string FileName(string artifactName, SbomKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactName);
        var invalid = System.IO.Path.GetInvalidFileNameChars().Concat(['/', '\\', ':']).ToHashSet();
        return string.Create(CultureInfo.InvariantCulture, $"{string.Concat(artifactName.Select(c => invalid.Contains(c) ? '_' : c))}.{Name(kind)}{Extension}");
    }

    /// <summary>
    /// Rewrites a bill of materials a tool has just written in the form the viewers and parsers in common use read (see <see cref="SbomDocument.Normalise"/>).
    /// The tools that make them call this once the file is written.
    /// </summary>
    public static void Normalise(AbsolutePath file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var normalised = SbomDocument.Normalise(file.ReadAllText());

        // a file made by a container can belong to its user (root, on Linux) and be unwritable to this one, while its folder is not: replace it rather than write over it
        file.DeleteFile();
        file.WriteAllText(normalised);
    }

    private static string Name(SbomKind kind) => kind switch
    {
        SbomKind.DotNet => "dotnet",
        SbomKind.Docker => "docker",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
