using Nuke.Common.IO;

namespace Nuke.Playbook.DotNet;

internal sealed class DotNetSolutionState : IDotNetSolutionStateMutator
{
    public AbsolutePath? BuildSolutionPath { get; private set; }
    public AbsolutePath? UnitTestSolutionPath { get; private set; }
    public AbsolutePath? IntegrationTestSolutionPath { get; private set; }

    public void SetBuildSolution(AbsolutePath solutionPath)
    {
        this.BuildSolutionPath = solutionPath;
    }

    public void SetUnitTestSolution(AbsolutePath solutionPath)
    {
        this.UnitTestSolutionPath = solutionPath;
    }

    public void SetIntegrationTestSolution(AbsolutePath solutionPath)
    {
        this.IntegrationTestSolutionPath = solutionPath;
    }
}
