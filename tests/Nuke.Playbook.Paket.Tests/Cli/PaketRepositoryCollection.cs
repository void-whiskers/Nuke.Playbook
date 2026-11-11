using Xunit;

namespace Nuke.Playbook.Paket.Tests.Cli;

/// <summary>Changing the current directory affects the whole process, so the tests that do run alone, not beside the others.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
#pragma warning disable CA1515, CA1711 // xUnit needs the definition public, and its name is what the attribute is for
public sealed class PaketRepositoryCollection
#pragma warning restore CA1515, CA1711
{
    public const string Name = "Paket repository";
}
