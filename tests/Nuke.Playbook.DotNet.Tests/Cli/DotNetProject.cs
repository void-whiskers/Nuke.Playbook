using System;
using System.IO;
using Nuke.Common.IO;

namespace Nuke.Playbook.DotNet.Tests.Cli;

/// <summary>
/// A real, tiny class library in a temp directory (whose name has a space in it, as a real checkout's can), for contract tests that run the real <c>dotnet</c>. It targets the framework the
/// installed SDK ships a targeting pack for and references no packages, so restoring needs no network.
/// </summary>
internal sealed class DotNetProject : IDisposable
{
    // the SDK bundles the targeting pack for its own framework only
    public const string Framework = "net10.0";

    private readonly string _root = Directory.CreateTempSubdirectory("playbook dotnet ").FullName;

    public DotNetProject(string source = "namespace Lib;\n\npublic class Class1\n{\n}\n", string properties = "", string items = "")
    {
        this.Folder = (AbsolutePath)Path.Combine(this._root, "Lib");
        this.ProjectFile = this.Folder / "Lib.csproj";
        this.SolutionFile = (AbsolutePath)Path.Combine(this._root, "Lib.sln");
        this.Output = (AbsolutePath)Path.Combine(this._root, "out");

        Directory.CreateDirectory(this.Folder);
        System.IO.File.WriteAllText(
            this.ProjectFile,
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{Framework}</TargetFramework>\n    <Version>1.2.3</Version>\n    {properties}\n  </PropertyGroup>\n  <ItemGroup>\n    {items}\n  </ItemGroup>\n</Project>\n");
        this.Write("Class1.cs", source);
    }

    public AbsolutePath Folder { get; }

    public AbsolutePath ProjectFile { get; }

    public AbsolutePath SolutionFile { get; }

    /// <summary>Somewhere to put packages, outside the project.</summary>
    public AbsolutePath Output { get; }

    public void Dispose() => Directory.Delete(this._root, recursive: true);

    /// <summary>Writes (or replaces) a file in the project's folder.</summary>
    public void Write(string name, string content) => System.IO.File.WriteAllText(this.Folder / name, content);
}
