using Nuke.Common.IO;

namespace Nuke.Playbook.DotNet;

/// <summary>
/// The read+write view - extends IDotNetSolutionState the same way IBuildContextMutator extends
/// IBuildContext, so a service needing both only resolves/injects one thing.
/// </summary>
internal interface IDotNetSolutionStateMutator : IDotNetSolutionState
{
    void SetBuildSolution(AbsolutePath solutionPath);
    void SetUnitTestSolution(AbsolutePath solutionPath);
    void SetIntegrationTestSolution(AbsolutePath solutionPath);
}
