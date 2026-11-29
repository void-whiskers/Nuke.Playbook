using Nuke.Common.IO;

namespace Nuke.Playbook.DotNet;

/// <summary>
/// Which solution files DotNetCreateSolutions has created this run, if any - null until that target
/// has run, or if there was nothing of that kind to build. Registered as a singleton instance by
/// IDotNet's Register, alongside DotNetSettings.
/// </summary>
public interface IDotNetSolutionState
{
    AbsolutePath? BuildSolutionPath { get; }
    AbsolutePath? UnitTestSolutionPath { get; }
    AbsolutePath? IntegrationTestSolutionPath { get; }
}
