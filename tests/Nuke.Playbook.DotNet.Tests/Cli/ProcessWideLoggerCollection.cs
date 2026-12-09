using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

/// <summary>
/// Serilog's logger is process-wide, so the tests that swap it run alone: xUnit runs this collection after every other collection in the
/// assembly has finished, so nothing else logs into the logger they swap in.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
#pragma warning disable CA1515, CA1711 // xUnit needs the definition public, and its name is what the attribute is for
public sealed class ProcessWideLoggerCollection
#pragma warning restore CA1515, CA1711
{
    public const string Name = "Process-wide logger";
}
