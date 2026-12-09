using Nuke.Playbook.DotNet.Cli.Internal;

namespace Nuke.Playbook.DotNet.Tests.Cli;

/// <summary>What the contract tests do to a <see cref="DotNetProject"/> before the step they test.</summary>
internal static class DotNetCliSteps
{
    public const string Release = "Release";

    /// <summary>Puts the project in its solution, restores it and builds it in Release.</summary>
    public static void RestoreAndBuild(this DotNetCli cli, DotNetProject project)
    {
        cli.CreateSolution(project.SolutionFile);
        cli.AddProjectsToSolution(project.SolutionFile, [project.ProjectFile]);
        cli.Restore(project.SolutionFile);
        cli.Build(project.SolutionFile, Release);
    }
}
