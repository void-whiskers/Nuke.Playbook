using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Paket.Cli.Internal;
using Xunit;

namespace Nuke.Playbook.Paket.Tests.Cli;

// Contract tests: PaketCli runs the real paket (the repository's pinned tool, from a manifest in a temporary repository) to pack a
// real project built in that repository. One class, so they run one at a time: paket packs every template it finds under its root.
[Collection(PaketRepositoryCollection.Name)]
public sealed class PaketCliTests : IDisposable
{
    private const string Framework = "net10.0";

    private readonly PaketCli _cli = new();
    private readonly string _files = Path.Combine(PaketRepository.Root, "Files");
    private readonly string _packages = Path.Combine(Directory.CreateTempSubdirectory("playbook-paket-packages-").FullName);
    private readonly string _project = Path.Combine(PaketRepository.Root, "Lib");
    private readonly string _workingDirectory = Environment.CurrentDirectory;

    public PaketCliTests()
    {
        Environment.CurrentDirectory = PaketRepository.Root;
        Directory.CreateDirectory(this._project);
        System.IO.File.WriteAllText(
            Path.Combine(this._project, "Lib.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{Framework}</TargetFramework>\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n</Project>\n");
        System.IO.File.WriteAllText(Path.Combine(this._project, "Class1.cs"), "namespace Lib;\n\npublic class Class1\n{\n}\n");
        System.IO.File.WriteAllText(Path.Combine(this._project, "paket.template"), "type project\nid Lib\nauthors Tester\ndescription A test package\n");
        PaketRepository.Run("build -c Release -nologo -v q -tl:off", this._project);
    }

    public void Dispose()
    {
        Environment.CurrentDirectory = this._workingDirectory;
        Directory.Delete(this._project, recursive: true);
        if (Directory.Exists(this._files))
        {
            Directory.Delete(this._files, recursive: true);
        }

        Directory.Delete(this._packages, recursive: true);
    }

    private string[] Packed() => Directory.GetFiles(this._packages).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    private string Nuspec(string package)
    {
        using var archive = ZipFile.OpenRead(Path.Combine(this._packages, package));
        using var reader = new StreamReader(archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void Pack_WritesThePackageAtTheProjectsVersionToTheDirectory()
    {
        this._cli.Pack((AbsolutePath)this._packages, "Release", new Dictionary<string, string>(StringComparer.Ordinal));

        this.Packed().Should().Equal("Lib.1.2.3.nupkg");
    }

    [Fact]
    public void Pack_WithASpecificVersion_PacksThatPackageAtIt()
    {
        this._cli.Pack((AbsolutePath)this._packages, "Release", new Dictionary<string, string>(StringComparer.Ordinal) { ["Lib"] = "4.5.6" });

        this.Packed().Should().Equal("Lib.4.5.6.nupkg");
        this.Nuspec("Lib.4.5.6.nupkg").Should().Contain("<version>4.5.6</version>");
    }

    [Fact]
    public void Pack_ToADirectoryWhosePathHasASpace_WritesThePackage()
    {
        var spaced = Directory.CreateTempSubdirectory("playbook paket spaced ").FullName;
        try
        {
            this._cli.Pack((AbsolutePath)spaced, "Release", new Dictionary<string, string>(StringComparer.Ordinal));

            Directory.GetFiles(spaced).Select(Path.GetFileName).Should().Equal("Lib.1.2.3.nupkg");
        }
        finally
        {
            Directory.Delete(spaced, recursive: true);
        }
    }

    [Fact]
    public void Pack_AFileTemplateLikeTheOneTheBuildWrites_PacksItsFilesAtTheVersionTheBuildGave()
    {
        // the text PaketTemplateBuilder writes for a PaketFile with no options set, other than the files and the id
        Directory.CreateDirectory(Path.Combine(this._files, "Content"));
        System.IO.File.WriteAllText(Path.Combine(this._files, "Content", "hello.txt"), "hello");
        System.IO.File.WriteAllText(
            Path.Combine(this._files, "paket.template"),
            "type file\nid Lib.Files\nversion 1.0.0\nauthors Tester\ndescription\n  A package of files\nfiles\n  Content/*.txt ==> content\n");

        this._cli.Pack((AbsolutePath)this._packages, "Release", new Dictionary<string, string>(StringComparer.Ordinal) { ["Lib.Files"] = "2.3.4" });

        this.Packed().Should().Contain("Lib.Files.2.3.4.nupkg", "the version the build gave replaces the one in the template");
        using var archive = ZipFile.OpenRead(Path.Combine(this._packages, "Lib.Files.2.3.4.nupkg"));
        archive.Entries.Select(e => e.FullName).Should().Contain("content/hello.txt");
    }

    [Fact]
    public void Pack_PacksTheConfigurationAskedFor()
    {
        // only Release has been built, so asking for Debug finds nothing to pack
        var pack = () => this._cli.Pack((AbsolutePath)this._packages, "Debug", new Dictionary<string, string>(StringComparer.Ordinal));

        pack.Should().Throw<Exception>();
    }
}
