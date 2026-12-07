using System.Diagnostics.CodeAnalysis;
using Xunit;

namespace Nuke.Playbook.EndToEnd.Tests;

// Every end-to-end run touches IBase's process-wide static container and plugin context, so the runs in this library must never
// overlap: they all carry this collection and xUnit serializes them. The runs that need real containers are in
// Nuke.Playbook.EndToEnd.Containers.Tests: the test runner gives each test library a process of its own, so those run beside these.
[CollectionDefinition(Name)]
[SuppressMessage("Performance", "CA1812", Justification = "xUnit collection-definition marker class - discovered by attribute, never instantiated directly, and xUnit1027 requires it public")]
[SuppressMessage("Performance", "CA1515", Justification = "xUnit collection-definition marker class - discovered by attribute, never instantiated directly, and xUnit1027 requires it public")]
public sealed class EndToEndRuns
{
    public const string Name = "End to end runs";
}
