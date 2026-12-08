using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Nuke.Common.IO;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Cli;

namespace Nuke.Playbook.TestHelpers.Fakes;

/// <summary>
/// Records what would have been invoked, for asserting on in service and end-to-end tests, rather than
/// actually shelling out.
/// </summary>
public sealed class FakeDotNetCli : IDotNetCli
{
    private readonly List<AbsolutePath> _builds = [];
    private readonly List<string> _calls = [];
    private readonly List<AbsolutePath> _coverageReports = [];

    private readonly List<AbsolutePath> _createdSolutions = [];

    private readonly List<(AbsolutePath Solution, bool VerifyOnly)> _formats = [];
    private readonly List<AbsolutePath> _packs = [];
    private readonly List<(AbsolutePath Project, AbsolutePath File, string Name, string Version, bool Application)> _sboms = [];
    private readonly List<(AbsolutePath Solution, AbsolutePath Project)> _projectsAddedToSolution = [];
    private readonly List<AbsolutePath> _publishes = [];
    private readonly List<AbsolutePath> _restores = [];
    private readonly List<AbsolutePath> _tests = [];

    /// <summary>What was asked of the CLI, in the order it was asked: <c>restore</c>, <c>format</c>, <c>build</c>, <c>test</c>, <c>pack</c>, <c>publish</c>.</summary>
    public IReadOnlyList<string> Calls => this._calls;

    public IReadOnlyCollection<AbsolutePath> CreatedSolutions => this._createdSolutions;
    public IReadOnlyCollection<(AbsolutePath Solution, AbsolutePath Project)> ProjectsAddedToSolution => this._projectsAddedToSolution;
    public IReadOnlyCollection<AbsolutePath> Restores => this._restores;
    public IReadOnlyCollection<AbsolutePath> Builds => this._builds;
    public IReadOnlyCollection<AbsolutePath> Publishes => this._publishes;
    public IReadOnlyCollection<AbsolutePath> Tests => this._tests;
    public IReadOnlyCollection<AbsolutePath> Packs => this._packs;

    /// <summary>The software bills of materials asked for, each also written to its file as a minimal CycloneDX document.</summary>
    public IReadOnlyCollection<(AbsolutePath Project, AbsolutePath File, string Name, string Version, bool Application)> Sboms => this._sboms;
    public IReadOnlyCollection<AbsolutePath> CoverageReports => this._coverageReports;

    /// <summary>Thrown by <see cref="GenerateSbom"/> as the tool failing is.</summary>
    public Exception? SbomException { get; set; }

    /// <summary>Thrown by <see cref="Test"/> after it has recorded the run, as a failing test run does.</summary>
    public Exception? TestException { get; set; }

    public IReadOnlyCollection<(AbsolutePath Solution, bool VerifyOnly)> Formats => this._formats;

    /// <summary>What a verifying format run reports; a run that applies fixes always succeeds.</summary>
    public bool CodeConforms { get; set; } = true;

    /// <summary>
    /// When set, <see cref="Pack"/> also writes the package each project would have made (named and versioned by the <c>PackageId</c> and
    /// <c>PackageVersion</c> the build stamped into the project), so something downstream - a real push - has a file to work with.
    /// </summary>
    public bool WritePackages { get; set; }

    public bool Format(AbsolutePath solutionPath, bool verifyOnly)
    {
        ArgumentNullException.ThrowIfNull(solutionPath);
        this._formats.Add((solutionPath, verifyOnly));
        this._calls.Add("format");
        FakeLog.Did("dotnet", $"format {solutionPath.Name} ({(verifyOnly ? "verify only" : "apply fixes")})");
        return !verifyOnly || this.CodeConforms;
    }

    public void CreateSolution(AbsolutePath solutionPath)
    {
        ArgumentNullException.ThrowIfNull(solutionPath);
        this._createdSolutions.Add(solutionPath);
        FakeLog.Did("dotnet", $"create solution {solutionPath.Name}");
    }

    public void AddProjectsToSolution(AbsolutePath solutionPath, IReadOnlyCollection<AbsolutePath> projectFiles)
    {
        ArgumentNullException.ThrowIfNull(solutionPath);
        ArgumentNullException.ThrowIfNull(projectFiles);
        foreach (var projectFile in projectFiles)
        {
            this._projectsAddedToSolution.Add((solutionPath, projectFile));
            FakeLog.Did("dotnet", $"add {projectFile.Name} to {solutionPath.Name}");
        }
    }

    public void Restore(AbsolutePath solutionPath)
    {
        ArgumentNullException.ThrowIfNull(solutionPath);
        this._restores.Add(solutionPath);
        this._calls.Add("restore");
        FakeLog.Did("dotnet", $"restore {solutionPath.Name}");
    }

    public void Build(AbsolutePath solutionPath, string configuration)
    {
        ArgumentNullException.ThrowIfNull(solutionPath);
        this._builds.Add(solutionPath);
        this._calls.Add("build");
        FakeLog.Did("dotnet", $"build {solutionPath.Name} ({configuration})");
    }

    public void Publish(IReadOnlyCollection<DotnetPublish> projects, string configuration)
    {
        ArgumentNullException.ThrowIfNull(projects);
        this._publishes.AddRange(projects.Select(p => p.ProjectFile));
        this._calls.Add("publish");
        FakeLog.Did("dotnet", $"publish {string.Join(", ", projects.Select(p => p.ProjectFile.Name))}");
    }

    public void Test(AbsolutePath solutionPath, AbsolutePath runSettingsFile, AbsolutePath resultsDirectory, string configuration)
    {
        ArgumentNullException.ThrowIfNull(solutionPath);
        this._tests.Add(solutionPath);
        this._calls.Add("test");
        FakeLog.Did("dotnet", $"test {solutionPath.Name}");

        if (this.TestException != null)
        {
            throw this.TestException;
        }
    }

    public void Pack(IReadOnlyCollection<DotnetPack> projects, AbsolutePath outputDirectory, string configuration)
    {
        ArgumentNullException.ThrowIfNull(projects);
        this._packs.AddRange(projects.Select(p => p.ProjectFile));
        this._calls.Add("pack");
        FakeLog.Did("dotnet", $"pack {string.Join(", ", projects.Select(p => p.ProjectFile.Name))}");
        if (!this.WritePackages)
        {
            return;
        }

        Directory.CreateDirectory(outputDirectory);
        foreach (var project in projects)
        {
            var properties = XDocument.Load(project.ProjectFile).Descendants().ToDictionary(e => e.Name.LocalName, e => e.Value, StringComparer.Ordinal);
            var id = properties.GetValueOrDefault("PackageId", project.Name);
            var version = properties.GetValueOrDefault("PackageVersion") ?? properties["Version"];
            using var package = FakeNugetPackageDownloader.Nupkg(id, version);
            using var file = System.IO.File.Create(outputDirectory / $"{id}.{version}.nupkg");
            package.CopyTo(file);
        }
    }

    public void GenerateSbom(AbsolutePath projectFile, AbsolutePath outputFile, string name, string version, bool application)
    {
        ArgumentNullException.ThrowIfNull(projectFile);
        ArgumentNullException.ThrowIfNull(outputFile);
        this._sboms.Add((projectFile, outputFile, name, version, application));
        this._calls.Add("sbom");
        FakeLog.Did("dotnet", $"sbom {name} {version}");

        if (this.SbomException != null)
        {
            throw this.SbomException;
        }

        Directory.CreateDirectory(outputFile.Parent);
        var bom = new { bomFormat = "CycloneDX", specVersion = "1.6", metadata = new { component = new { type = application ? "application" : "library", name, version } } };
        System.IO.File.WriteAllText(outputFile, System.Text.Json.JsonSerializer.Serialize(bom));
    }

    public void GenerateCoverageReport(AbsolutePath reportsGlob, AbsolutePath targetDirectory, string tag)
    {
        this._coverageReports.Add(targetDirectory);
        FakeLog.Did("dotnet", $"coverage report {tag}");
    }
}
