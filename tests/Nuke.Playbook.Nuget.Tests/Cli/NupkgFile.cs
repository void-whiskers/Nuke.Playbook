using System.IO;
using System.IO.Compression;
using System.Text;
using Nuke.Common.IO;

namespace Nuke.Playbook.Nuget.Tests.Cli;

/// <summary>A package a push accepts: a zip holding a nuspec (a real package also holds relationships and content types, which a push does not look at).</summary>
internal static class NupkgFile
{
    public static AbsolutePath Create(string folder, string id, string version)
    {
        var path = Path.Combine(folder, $"{id}.{version}.nupkg");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry($"{id}.nuspec");
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write($"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>{id}</id>
                <version>{version}</version>
                <authors>Tester</authors>
                <description>A test package</description>
              </metadata>
            </package>
            """);
        return (AbsolutePath)path;
    }
}
