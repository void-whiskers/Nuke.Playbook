using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.DotNet.Action;

public abstract class DotnetTest : DotnetAction, IUnversioned
{
    public IReadOnlyCollection<string>? CoverageIncludes { get; init; }
    public IReadOnlyCollection<string>? CoverageExcludes { get; init; }
}
