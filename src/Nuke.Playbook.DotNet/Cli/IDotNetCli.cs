using Nuke.Common.IO;
using Nuke.Playbook.DotNet.Action;

namespace Nuke.Playbook.DotNet.Cli;

/// <summary>
/// Thin wrapper over the real `dotnet` CLI calls IDotNet's targets make. Implementations just
/// prepare and invoke the real tool - no branching/decision logic belongs here. Contract-tested against the real `dotnet`.
/// </summary>
public interface IDotNetCli
{
    void Restore(AbsolutePath solutionPath);

    void Build(AbsolutePath solutionPath, string configuration);

    void Publish(IReadOnlyCollection<DotnetPublish> projects, string configuration);

    void Test(AbsolutePath solutionPath, AbsolutePath runSettingsFile, AbsolutePath resultsDirectory, string configuration);

    void Pack(IReadOnlyCollection<DotnetPack> projects, AbsolutePath outputDirectory, string configuration);

    /// <summary>
    /// Writes the CycloneDX software bill of materials of a restored project (its resolved dependencies) to <paramref name="outputFile"/>, named and versioned as the
    /// package it goes into. Run with the CycloneDX tool from the repository's tool manifest.
    /// </summary>
    void GenerateSbom(AbsolutePath projectFile, AbsolutePath outputFile, string name, string version, bool application);

    void GenerateCoverageReport(AbsolutePath reportsGlob, AbsolutePath targetDirectory, string tag);

    void CreateSolution(AbsolutePath solutionPath);

    /// <summary>
    /// Adds every project to the solution, in as few <c>dotnet sln add</c> calls as the command line allows (one, for all but very large repositories).
    /// </summary>
    void AddProjectsToSolution(AbsolutePath solutionPath, IReadOnlyCollection<AbsolutePath> projectFiles);

    /// <summary>
    /// Checks (<paramref name="verifyOnly"/>) or applies the formatting and style rules the repository's .editorconfig sets for every project in
    /// the solution. Returns false when verifying found something that does not conform.
    /// </summary>
    bool Format(AbsolutePath solutionPath, bool verifyOnly);
}
