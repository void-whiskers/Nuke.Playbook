using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.DotNet;
using Nuke.Common.Utilities;
using Nuke.Playbook.DotNet.Action;
using Nuke.Playbook.Exceptions;
using Nuke.Playbook.Sbom;
using Serilog;

namespace Nuke.Playbook.DotNet.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DotNetCli : IDotNetCli
{
    // whitespace and style only: the compiler already runs the analyzers, and a second analyzer pass here reports a different set (it ignores
    // project-level suppressions), so including it would fail a build the compiler is happy with.
    //
    // The formatter's output is only logged when it finds something to fix. It says things on a clean run that are not about the code, such as
    // "Warnings were encountered while loading the workspace" for a project that references a source generator of this repository, and the build log
    // reports each of those as an error although nothing is wrong.
    public bool Format(AbsolutePath solutionPath, bool verifyOnly)
    {
        if (!verifyOnly)
        {
            // Applying fixes exits 0 whatever is left: a rule with no automatic fix (a naming violation, for one: "Unable to fix IDE1006") is only
            // mentioned in the output. Whether the code conforms is decided by checking it afterwards, as a build that only verifies does.
            var applied = new List<(OutputType Type, string Text)>();
            RunFormat(solutionPath, verify: false, applied);
            Log.Debug("dotnet format applied what it could fix ({lines} lines of output)", applied.Count);
        }

        var output = new List<(OutputType Type, string Text)>();
        var clean = RunFormat(solutionPath, verify: true, output);

        if (clean)
        {
            Log.Debug("dotnet format found nothing to change. Its output ({lines} lines) is only shown when it does", output.Count);
        }
        else
        {
            // what went wrong is a line of the form "path(line,col): error CODE: message", and those are what the build's closing summary should hold, not the lines
            // around them: the workspace warning is noise (see above), so it is only kept in the log at debug
            var workspace = Environment.GetEnvironmentVariable("GITHUB_WORKSPACE");
            foreach (var (type, text) in output)
            {
                if (text.Contains(WorkspaceWarning, StringComparison.Ordinal))
                {
                    Log.Debug("dotnet format: {text}", text);
                }
                else if (TidyDiagnostic(text, workspace) is { } diagnostic)
                {
                    Log.Error("{diagnostic}", diagnostic);
                }
                else
                {
                    ProcessTasks.DefaultLogger(type, text);
                }
            }
        }

        return clean;
    }

    // Nothing is restored here: the solution is restored once beforehand (the formatter would restore each solution for each of its two passes).
    // The arguments are an interpolated string so Nuke builds them (a plain string is passed as one argument), and the options are written
    // out as text rather than interpolated: a raw ({value:r}) value is treated as a secret and shows as [REDACTED] in the build log. The solution
    // comes straight after the subcommand - --severity takes several values, so a path after it would be read as one of them.
    private static bool RunFormat(AbsolutePath solutionPath, bool verify, List<(OutputType Type, string Text)> output)
    {
        var clean = true;
        var handler = (IProcess process) =>
        {
            clean &= process.ExitCode == 0;
            return (object?)null;
        };
        void Collect(OutputType type, string text) => output.Add((type, text));

        if (verify)
        {
            DotNetTasks.DotNet($"format whitespace {solutionPath} --no-restore --verbosity minimal --verify-no-changes", logger: Collect, exitHandler: handler);
            DotNetTasks.DotNet($"format style {solutionPath} --severity warn --no-restore --verbosity minimal --verify-no-changes", logger: Collect, exitHandler: handler);
        }
        else
        {
            DotNetTasks.DotNet($"format whitespace {solutionPath} --no-restore --verbosity minimal", logger: Collect, exitHandler: handler);
            DotNetTasks.DotNet($"format style {solutionPath} --severity warn --no-restore --verbosity minimal", logger: Collect, exitHandler: handler);
        }

        return clean;
    }

    private const string WorkspaceWarning = "Warnings were encountered while loading the workspace";

    private static readonly Regex _diagnosticPattern = new(
        @"^(?<location>.+\(\d+,\d+\)): (?<severity>error|warning) (?<code>\S+): (?<message>.*?)(?: \[[^\]]+\.(?:cs|vb|fs)proj\])?\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    /// A formatter diagnostic as one short line: the file relative to the repository (when its folder is known) without the project it was found through,
    /// or null when the line is not a diagnostic.
    /// </summary>
    internal static string? TidyDiagnostic(string line, string? workspace)
    {
        var match = _diagnosticPattern.Match(line.Trim());
        if (!match.Success)
        {
            return null;
        }

        var location = match.Groups["location"].Value;
        if (!string.IsNullOrEmpty(workspace) && location.StartsWith(workspace.TrimEnd('/') + "/", StringComparison.Ordinal))
        {
            location = location[(workspace.TrimEnd('/').Length + 1)..];
        }

        return $"{location}: {match.Groups["severity"].Value} {match.Groups["code"].Value}: {match.Groups["message"].Value}";
    }

    public void Restore(AbsolutePath solutionPath)
    {
        DotNetTasks.DotNetRestore(cfg =>
            cfg.SetProjectFile(solutionPath)
                .AddProcessAdditionalArguments("--nologo")
                .SetForce(true)
                .AddProcessAdditionalArguments("-tl:off")
        );
    }

    public void Build(AbsolutePath solutionPath, string configuration)
    {
        DotNetTasks.DotNetBuild(cfg =>
            cfg.SetConfiguration(configuration)
                .SetProjectFile(solutionPath)
                .SetNoRestore(true)
                .SetNoLogo(true)
                .SetNoIncremental(true)
                .SetProperty("m", Math.Clamp(Environment.ProcessorCount / 2, 1, Environment.ProcessorCount))
                .EnableDeterministic()
                // embed debug/symbol info into dlls
                .SetProperty("DebugType", "embedded")
                .SetProperty("DebugSymbols", "true")
                .SetProperty("UseSharedCompilation", "false")
                .AddProcessAdditionalArguments("-tl:off")
        );
    }

    public void Publish(IReadOnlyCollection<DotnetPublish> projects, string configuration)
    {
        DotNetTasks.DotNetPublish(cfg =>
            cfg.SetConfiguration(configuration)
                .SetProperty("m", Math.Clamp(Environment.ProcessorCount / 2, 1, Environment.ProcessorCount))
                .SetNoBuild(true)
                .SetNoRestore(true)
                .SetNoLogo(true)
                .SetDeterministic(true)
                .SetProperty("CopyOutputSymbolsToPublishDirectory", "false")
                .AddProcessAdditionalArguments("-tl:off")
                .CombineWith(
                    projects,
                    (s, p) =>
                        s.SetProject(p.ProjectFile)
                            .SetSelfContained(p.SelfContained)
                            .SetFramework(p.TargetFramework)
                            .WhenNotNull(
                                p.Runtime,
                                (r, _) => r.SetRuntime(p.Runtime)
                            )
                )
        );
    }

    public void Test(AbsolutePath solutionPath, AbsolutePath runSettingsFile, AbsolutePath resultsDirectory, string configuration)
    {
        DotNetTasks.DotNetTest(s =>
            s.SetProjectFile(solutionPath)
                .EnableNoRestore()
                .EnableNoBuild()
                .EnableNoLogo()
                .SetResultsDirectory(resultsDirectory)
                .SetSettingsFile(runSettingsFile)
                .SetConfiguration(configuration)
                .AddProcessAdditionalArguments("-tl:off")
                // always on, not just IsLocalBuild - the PR comment needs this in CI too
                .SetLoggers("junit;LogFileName={assembly}-test-results.xml")
                // normal: a test that failed shows its output, and one that passed does not. Detailed shows the output of every test, which for the
                // end-to-end tests is the log of a whole build each, tens of thousands of lines of the real build's own
                .When(
                    _ => !NukeBuild.IsLocalBuild,
                    s => s.AddLoggers("console;verbosity=normal")
                )
        );
    }

    public void Pack(IReadOnlyCollection<DotnetPack> projects, AbsolutePath outputDirectory, string configuration)
    {
        DotNetTasks.DotNetPack(cfg =>
            cfg.EnableNoRestore()
                .EnableNoBuild()
                .EnableNoLogo()
                .SetConfiguration(configuration)
                .SetOutputDirectory(outputDirectory)
                .SetIncludeSymbols(false)
                // --no-build packs what Build produced, so it has to agree with Build about symbols: a dotnet tool
                // copies its pdb when packing, and with embedded symbols there isn't one to find
                .EnableDeterministic()
                .SetProperty("DebugType", "embedded")
                .SetProperty("DebugSymbols", "true")
                .AddProcessAdditionalArguments("-tl:off")
                .CombineWith(projects, (s, l) => s.SetProject(l.ProjectFile))
        );
    }

    public void GenerateSbom(AbsolutePath projectFile, AbsolutePath outputFile, string name, string version, bool application)
    {
        ArgumentNullException.ThrowIfNull(projectFile);
        ArgumentNullException.ThrowIfNull(outputFile);

        // the project is already restored by the build (--disable-package-restore): the tool reads what that restore wrote
        var arguments = string.Join(' ',
            "CycloneDX", Quoted(projectFile), "--output", Quoted(outputFile.Parent), "--filename", Quoted(outputFile.Name),
            "--output-format Json --disable-package-restore --set-nuget-purl --spec-version", SbomFiles.SpecVersion,
            "--set-name", Quoted(name), "--set-version", Quoted(version), "--set-type", application ? "Application" : "Library");

        try
        {
            DotNetTasks.DotNet($"{arguments:r}", logInvocation: true, logOutput: true);
        }
        catch (ProcessException exception)
        {
            throw new BuildConfigurationException(
                $"Could not make the software bill of materials of {projectFile.Name}. The CycloneDX tool is run from the repository's tool manifest: add it with `dotnet tool install CycloneDX`. {exception.Message}", exception);
        }

        SbomFiles.Normalise(outputFile);
    }

    private static string Quoted(string value) => $"\"{value}\"";

    public void GenerateCoverageReport(AbsolutePath reportsGlob, AbsolutePath targetDirectory, string tag)
    {
        DotNetTasks.DotNet($"reportgenerator -reports:{reportsGlob} -targetdir:{targetDirectory} -reporttypes:HtmlInline -tag:{tag}");
    }

    public void CreateSolution(AbsolutePath solutionPath)
    {
        DotNetTasks.DotNet($"new sln -n {solutionPath.NameWithoutExtension} -o {solutionPath.Parent} --format sln", logOutput: false, logInvocation: false);
    }

    // `dotnet sln add` takes any number of projects, and each call costs a process start (~0.75s on a CI runner, 38 of them for this repository).
    // The projects go in chunks so a large repository's command line stays well inside Windows' limit of 32,767 characters.
    private const int ProjectsPerSolutionAdd = 50;

    public void AddProjectsToSolution(AbsolutePath solutionPath, IReadOnlyCollection<AbsolutePath> projectFiles)
    {
        foreach (var chunk in projectFiles.Chunk(ProjectsPerSolutionAdd))
        {
            var projects = string.Join(' ', chunk.Select(p => Quoted(p)));
            DotNetTasks.DotNet($"sln {solutionPath} add {projects:nq}", logOutput: false, logInvocation: false);
        }
    }
}
