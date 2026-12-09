using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Context;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.DotNet.Cli;
using Nuke.Playbook.DotNet.Files.Test;
using Nuke.Playbook.DotNet.Meta;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.File;
using Nuke.Playbook.File.Embedded;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Nuget.Cli;
using Nuke.Playbook.Sbom;
using Nuke.Playbook.Testing;
using Nuke.Playbook.Versioning;
using Serilog;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.DotNet.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DotNetService : IDotNetService
{
    // the project files the CycloneDX tool reads: a database's .proj, say, is no .NET project, whatever it is made into
    private static readonly string[] _sbomProjectExtensions = [".csproj", ".fsproj", ".vbproj"];

    private readonly IBuildContextMutator _buildContext;
    private readonly IDotNetCli _cli;
    private readonly IFileRegistry _fileRegistry;
    private readonly IFileSystem _fileSystem;
    private readonly INugetPushCli _nugetPushCli;
    private readonly INugetService<NugetV3Feed> _nugetService;
    private readonly DotNetSettings _settings;
    private readonly IDotNetSolutionStateMutator _solutionState;

    public DotNetService(IBuildContextMutator buildContext, IDotNetSolutionStateMutator solutionState, DotNetSettings settings, IDotNetCli cli, INugetPushCli nugetPushCli, INugetService<NugetV3Feed> nugetService, IFileSystem fileSystem,
        IFileRegistry fileRegistry)
    {
        this._buildContext = buildContext;
        this._solutionState = solutionState;
        this._settings = settings;
        this._cli = cli;
        this._nugetPushCli = nugetPushCli;
        this._nugetService = nugetService;
        this._fileSystem = fileSystem;
        this._fileRegistry = fileRegistry;
    }

    public void CreateSolutions()
    {
        var buildSolutionFilePath = this.SolutionPath("build");

        var compiled = this._buildContext.AllCompiledProjects().SelectMany(c => c.Actions).ToArray();
        var unitTests = this._buildContext.AllUnitTestProjects().SelectMany(c => c.Actions).ToArray();
        var integrationTests = this._buildContext.AllIntegrationTestProjects().SelectMany(c => c.Actions).ToArray();

        if (compiled.Length == 0)
        {
            return;
        }

        Log.Debug("Creating build solution: {solution}", NukeBuild.RootDirectory.GetRelativePathTo(buildSolutionFilePath));
        this.CreateSolution(buildSolutionFilePath, compiled);
        this._solutionState.SetBuildSolution(buildSolutionFilePath);

        if (unitTests.Length == 0 && integrationTests.Length == 0)
        {
            Log.Warning("You have no tests at all! naughty...");
        }
        else
        {
            if (this.TryCreateTestSolution("unit-test", unitTests, out var coreUnit))
            {
                this._solutionState.SetUnitTestSolution(coreUnit);
            }

            if (this.TryCreateTestSolution("int-test", integrationTests, out var coreInt))
            {
                this._solutionState.SetIntegrationTestSolution(coreInt);
            }
        }

        foreach (var publish in this._buildContext.ChangedPublishProjects())
        {
            Log.Debug("Project will be published after compilation: {project}", publish.Name);
        }
    }

    public void ApplyVersioning()
    {
        // the artifact name is the package id and the full version (prerelease and build included) is the package version,
        // whatever the project file says: Version above is only major.minor.patch, which is what dotnet pack would
        // otherwise name a prerelease build after. Goes in the same write as the version values below, since the file
        // registry restores each recorded edit in turn and a second edit of one file would put the first back
        var packages = this._buildContext.ChangedPackableProjects()
            .SelectMany(item => item.Actions.Select(action => (action.ProjectFile, Id: action.NativeName, Version: item.Version.VersionAtBuildTime)))
            .ToDictionary(p => p.ProjectFile);

        var versionedProjects = this._buildContext.ChangedCompiledVersionedProjects().WhereAction(a => a.Versioned);
        foreach (var project in versionedProjects)
        {
            var version = this._buildContext.IsBuildType(BuildType.ReleaseCandidate) ? project.Version.VersionAtBuildTime.ReleaseVersion() : project.Version.VersionAtBuildTime;
            var versionData = BuildVersionData(version, this._buildContext.GitRepository.Commit);

            foreach (var action in project.Actions)
            {
                Log.Debug("Setting project {project} to version {version}", action.ProjectFile, version.ToString());

                var values = packages.TryGetValue(action.ProjectFile, out var package)
                    ? new Dictionary<string, string>(versionData, StringComparer.Ordinal) { ["PackageId"] = package.Id, ["PackageVersion"] = package.Version.ToString() }
                    : versionData;
                action.SetVersioningAttributes(this._fileSystem, this._fileRegistry, values);
            }
        }
    }

    public void Format(bool applyFixes)
    {
        if (!this._cli.Format(Required(this._solutionState.BuildSolutionPath, "build"), verifyOnly: !applyFixes))
        {
            throw new BuildConfigurationException(
                $"The code does not match the repository's DotNet formatting and style rules! "
                + "Run the build locally with --LintFix to apply the fixes.");
        }
    }

    public void Restore()
    {
        this._cli.Restore(Required(this._solutionState.BuildSolutionPath, "build"));
    }

    public void Compile()
    {
        this._cli.Build(Required(this._solutionState.BuildSolutionPath, "build"), this._settings.Configuration);
    }

    public void Publish()
    {
        var projects = this._buildContext.BuildItems.OnlyChanged().WithAction<DotnetPublish>().SelectMany(i => i.Actions).ToArray();

        this._cli.Publish(projects, this._settings.Configuration);
    }

    public void RunUnitTests(bool generateCoverageReport)
    {
        var runSettings = this.EnsureRunSettingsFile<DotnetUnitTest>();
        var resultDir = this._settings.DotnetTempDirectory / "unit-test";

        try
        {
            this._cli.Test(Required(this._solutionState.UnitTestSolutionPath, "unit test"), runSettings, resultDir, this._settings.Configuration);
        }
        finally
        {
            // parse regardless of pass/fail so a failing PR comment can still show what failed;
            // any test-failure exception above still propagates after this
            this._buildContext.SetUnitTestSummaries(ParseJunitTestResults(this._fileSystem, resultDir));
        }

        if (generateCoverageReport)
        {
            this._cli.GenerateCoverageReport(
                this._settings.DotnetTempDirectory / "unit-test/**/coverage.cobertura.xml",
                this._settings.DotnetTempDirectory / "coverage" / "unit",
                this._buildContext.BuildVersion.VersionAtBuildTime.ToString());
        }
    }

    public void RunIntegrationTests(bool generateCoverageReport)
    {
        var runSettings = this.EnsureRunSettingsFile<DotnetIntegrationTest>();
        var resultDir = this._settings.DotnetTempDirectory / "integration-test";

        try
        {
            this._cli.Test(Required(this._solutionState.IntegrationTestSolutionPath, "integration test"), runSettings, resultDir, this._settings.Configuration);
        }
        finally
        {
            // parse regardless of pass/fail so a failing PR comment can still show what failed;
            // any test-failure exception above still propagates after this
            this._buildContext.SetIntegrationTestSummaries(ParseJunitTestResults(this._fileSystem, resultDir));
        }

        if (generateCoverageReport)
        {
            this._cli.GenerateCoverageReport(
                this._settings.DotnetTempDirectory / "integration-test/**/coverage.cobertura.xml",
                this._settings.DotnetTempDirectory / "coverage" / "integration",
                this._buildContext.BuildVersion.VersionAtBuildTime.ToString());
        }
    }

    // The software bill of materials of each package and application of the repository. A bill is made from the project's restored dependencies, which a
    // package does not hold, so it is made from the restored project: by a candidate, to be collected into the SBOM package, or by a release that has no package to take them from.
    public void GenerateSbom()
    {
        var tempDir = this._buildContext.TempDir;
        // a release names each at the version it releases: its own for what it promotes (the candidate's, without the prerelease part), and the one already released
        // for the rest
        var release = this._buildContext.IsBuildType(BuildType.Release);

        // every item, changed or not: the bills of materials of a release are of the whole repository
        foreach (var item in this._buildContext.BuildItems.WithAction<IBuildArtifact>())
        {
            var artifacts = item.Actions.Where(a => a.HasProjectSbom).ToArray();
            if (artifacts.Length == 0)
            {
                continue;
            }

            var projectFile = item.GetProjectFile(this._fileSystem);
            if (projectFile == null || !_sbomProjectExtensions.Contains(projectFile.Extension, StringComparer.OrdinalIgnoreCase))
            {
                Log.Debug("{item} has no .NET project (a .csproj, .fsproj or .vbproj), so there is nothing to make a software bill of materials from", item.Name);
                continue;
            }

            foreach (var artifact in artifacts)
            {
                var file = SbomFiles.For(tempDir, SbomKind.DotNet, artifact.NativeName);
                this._fileSystem.Directory.CreateDirectory(file.Parent);
                var version = release ? item.Version.VersionAtBuildTime.ReleaseVersion() : item.Version.VersionAtBuildTime;
                this._cli.GenerateSbom(projectFile, file, artifact.NativeName, version.ToString(), artifact is IDeploymentArtifact);
            }
        }
    }

    public void NugetPack()
    {
        var projects = this._buildContext.ChangedPackableProjects().SelectMany(i => i.Actions).ToArray();

        this._cli.Pack(projects, this._settings.NuGetPackageDirectory, this._settings.Configuration);
    }

    public void NugetPush(string? nugetFeed, string? nugetToken)
    {
        Log.Debug("Looking for packages in {packagesLocation}/**/*.nupkg", this._settings.NuGetPackageDirectory);

        var globbedFiles = this._fileSystem.GlobFiles(this._settings.NuGetPackageDirectory, "*.nupkg");
        var nugetPackagesToPublish = SelectPackagesToPush(globbedFiles, this._buildContext.ChangedPackableProjects());

        Log.Debug("Found {numberOfPackages} to publish.", nugetPackagesToPublish.Count);

        if (string.IsNullOrWhiteSpace(nugetFeed))
        {
            if (nugetPackagesToPublish.Count > 0)
            {
                Log.Warning(
                    "No Nuget feed provided, cannot push packages. The build would have pushed the following packages: {packages}",
                    nugetPackagesToPublish);
            }
            else
            {
                Log.Warning("Nothing found to publish at all. ");
            }
        }
        else
        {
            // run nuget push for each package we found to push
            this._nugetPushCli.Push(nugetPackagesToPublish, nugetFeed, nugetToken);
        }
    }

    public async Task PromoteAsync(string? nugetFeed, string? nugetToken)
    {
        var packagesToPromote = this._buildContext
            .PromotableDotNetPackages()
            .SelectMany(i => i.Actions.Select(a => new LibraryPromotion { Versions = i.Version, Artifact = a }))
            .ToArray();

        if (string.IsNullOrWhiteSpace(nugetFeed) || string.IsNullOrWhiteSpace(nugetToken))
        {
            Log.Warning("No Nuget feed/token provided, cannot promote packages. The build would have promoted: {packages}",
                packagesToPromote.Select(p => p.Artifact.NativeFullName));
            return;
        }

        var promotedFolder = await this._nugetService.PromoteLibrariesAsync(
            this._settings.NuGetPromoteDirectory,
            packagesToPromote).ConfigureAwait(false);

        if (promotedFolder != null)
        {
            var nugetPackagesToPublish = this._fileSystem.GlobFiles(promotedFolder, "*.nupkg");
            Log.Debug("Found {numberOfPackages} to publish.", nugetPackagesToPublish.Count);

            this._nugetPushCli.Push(nugetPackagesToPublish, nugetFeed, nugetToken);
        }
    }

    // the targets that call these only run when the solution was found, so a missing one is a bug in the wiring
    private static AbsolutePath Required(AbsolutePath? solution, string kind) =>
        solution ?? throw new BuildConfigurationException($"There is no {kind} solution to run against");

    // Each generated solution has a folder of its own. Tools and packages that find "the" solution by looking for *.sln beside a project's
    // solution (Verify does) refuse to work when there are several in one folder, and the format step would then silently skip the project.
    private AbsolutePath SolutionPath(string name) => this._settings.DotnetTempDirectory / "solutions" / name / $"{name}.sln";

    private bool TryCreateTestSolution<T>(string testType, IReadOnlyCollection<T> tests, [NotNullWhen(true)] out AbsolutePath? solutionPath)
        where T : DotnetAction
    {
        if (tests.Count > 0)
        {
            var path = this.SolutionPath(testType);
            Log.Debug("Creating [{testType}] solution: {path}", testType, NukeBuild.RootDirectory.GetRelativePathTo(path));
            this.CreateSolution(path, tests);
            solutionPath = path;
            return true;
        }

        solutionPath = null;
        return false;
    }

    private void CreateSolution(AbsolutePath solutionPath, IEnumerable<DotnetAction> projects)
    {
        if (this._fileSystem.File.Exists(solutionPath))
        {
            throw new InvalidOperationException($"Solution {solutionPath} already exists.");
        }

        this._fileSystem.Directory.CreateDirectory(solutionPath.Parent!); // a solution path always has a parent folder
        this._cli.CreateSolution(solutionPath);

        var projectFiles = projects.Select(p => p.ProjectFile).ToArray();
        foreach (var projectFile in projectFiles)
        {
            Log.Debug("Adding {project} to solution", NukeBuild.RootDirectory.GetRelativePathTo(projectFile));
        }

        this._cli.AddProjectsToSolution(solutionPath, projectFiles);
    }

    private AbsolutePath EnsureRunSettingsFile<T>() where T : DotnetTest
    {
        var testActions = this._buildContext.BuildItems.WithAction<T>().SelectMany(i => i.Actions).ToArray();
        var runSettingsFileName = $"{testActions.First().Type}.runsettings";
        var includes = testActions.SelectMany(a => a.CoverageIncludes ?? []).Distinct(StringComparer.Ordinal).ToArray();

        // a test project's own assembly is never what is measured (taken to be named for its project file), whatever the meta files say
        var excludes = testActions
            .SelectMany(a => a.CoverageExcludes ?? [])
            .Concat(testActions.Select(a => $"[{a.ProjectFile.NameWithoutExtension}]*"))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var runSettingsFile = this._settings.DotnetTempDirectory / "test" / runSettingsFileName;
        if (this._fileSystem.File.Exists(runSettingsFile))
        {
            return runSettingsFile;
        }

        EmbeddedExtensions.WriteToDisk<TestFiles>(this._fileSystem, "coverage.runsettings", runSettingsFile);

        // stitch in the includes and excludes from the context
        const string includeNode =
            "/RunSettings/DataCollectionRunSettings/DataCollectors/DataCollector/Configuration/Include";
        const string excludeNode =
            "/RunSettings/DataCollectionRunSettings/DataCollectors/DataCollector/Configuration/Exclude";

        var document = XDocument.Load(runSettingsFile, LoadOptions.PreserveWhitespace);

        SetNodeValue(document, includeNode, includes);
        SetNodeValue(document, excludeNode, excludes);

        var writerSettings = new XmlWriterSettings
        { OmitXmlDeclaration = document.Declaration == null, Encoding = Encoding.UTF8, Indent = true };
        using var xmlWriter = XmlWriter.Create(runSettingsFile, writerSettings);
        document.Save(xmlWriter);

        return runSettingsFile;

        void SetNodeValue(XDocument doc, string path, IReadOnlyCollection<string> values)
        {
            var node = doc.XPathSelectElement(path);
            if (node != null)
            {
                node.Value = string.Join(",", values);
            }
            else
            {
                throw new BuildConfigurationException($"Failed to find XPath: {path} in run settings file {runSettingsFile}");
            }
        }
    }

    private static IReadOnlyCollection<ProjectTestSummary> ParseJunitTestResults(IFileSystem fileSystem, AbsolutePath directory)
    {
        if (!fileSystem.Directory.Exists(directory))
        {
            return [];
        }

        return fileSystem.GlobFiles(directory, "**/*-test-results.xml")
            .Select(ParseJunitFile)
            .ToArray();
    }

    private static ProjectTestSummary ParseJunitFile(AbsolutePath file)
    {
        const string fileSuffix = "-test-results.xml";

        var document = XDocument.Load(file);
        var testSuites = document.Root?.Elements("testsuite") ?? [];

        var total = 0;
        var failed = 0;
        var skipped = 0;
        var duration = TimeSpan.Zero;
        var failedTests = new List<string>();

        foreach (var testSuite in testSuites)
        {
            total += (int?)testSuite.Attribute("tests") ?? 0;
            failed += ((int?)testSuite.Attribute("failures") ?? 0) + ((int?)testSuite.Attribute("errors") ?? 0);
            skipped += (int?)testSuite.Attribute("skipped") ?? 0;
            duration += TimeSpan.FromSeconds((double?)testSuite.Attribute("time") ?? 0);

            foreach (var testCase in testSuite.Elements("testcase"))
            {
                if (testCase.Element("failure") == null && testCase.Element("error") == null)
                {
                    continue;
                }

                var className = (string?)testCase.Attribute("classname") ?? string.Empty;
                var name = (string?)testCase.Attribute("name") ?? string.Empty;
                failedTests.Add($"{className}.{name}");
            }
        }

        var projectName = file.Name.EndsWith(fileSuffix, StringComparison.OrdinalIgnoreCase)
            ? file.Name[..^fileSuffix.Length]
            : file.NameWithoutExtension;

        return new ProjectTestSummary
        {
            ProjectName = projectName,
            Total = total,
            Failed = failed,
            Skipped = skipped,
            Duration = duration,
            FailedTests = failedTests,
        };
    }

    // the MSBuild Version/AssemblyVersion/FileVersion/InformationalVersion properties to stamp onto a
    // compiled project - InformationalVersion embeds the git commit so an RC build's assembly can be
    // traced back to the exact commit it was promoted from without recompiling.
    private static IReadOnlyDictionary<string, string> BuildVersionData(Version version, string gitCommit)
    {
        var informationalVersion = new StringBuilder($"{version.Major}.{version.Minor}.{version.Patch}");

        if (!string.IsNullOrWhiteSpace(version.Prerelease))
        {
            informationalVersion.Append('-').Append(version.Prerelease);
        }

        if (!string.IsNullOrWhiteSpace(version.Build))
        {
            informationalVersion.Append('.').Append(version.Build);
        }

        informationalVersion.Append('.').Append(gitCommit);

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Version", $"{version.Major}.{version.Minor}.{version.Patch}" },
            { "AssemblyVersion", $"{version.Major}.{version.Minor}.{version.Patch}" },
            { "FileVersion", $"{version.Major}.{version.Minor}.{version.Patch}.{(string.IsNullOrWhiteSpace(version.Build) ? "0" : version.Build)}" },
            { "InformationalVersion", informationalVersion.ToString() },
        };
    }

    // which .nupkg files on disk actually correspond to a changed build item this build
    private static IReadOnlyCollection<AbsolutePath> SelectPackagesToPush<T>(
        IReadOnlyCollection<AbsolutePath> globbedNupkgFiles,
        IReadOnlyCollection<VersionedBuildItem<T>> changedPackages)
        where T : IBuildArtifact =>
        globbedNupkgFiles
            .Join(
                changedPackages.SelectMany(item => item.Actions.Select(action => $"{action.NativeName}.{item.Version.VersionAtBuildTime}")),
                file => file.NameWithoutExtension,
                key => key,
                (file, _) => file, StringComparer.Ordinal)
            .ToArray();
}
