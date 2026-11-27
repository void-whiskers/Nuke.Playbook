using Nuke.Common.IO;

namespace Nuke.Playbook.Paket.Cli;

/// <summary>
/// Thin wrapper over the real `paket`/`dotnet nuget` CLI calls IPaket's targets make. Implementations
/// just prepare and invoke the real tool - no branching/decision logic belongs here. Contract-tested against the real paket.
/// </summary>
public interface IPaketCli
{
    void Pack(AbsolutePath packageDirectory, string? configuration, IReadOnlyDictionary<string, string> specificVersions);
}
