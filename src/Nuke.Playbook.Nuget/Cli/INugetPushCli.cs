using Nuke.Common.IO;

namespace Nuke.Playbook.Nuget.Cli;

/// <summary>
/// Thin wrapper over `dotnet nuget push` - shared by every plugin that pushes its own nuget packages
/// (Paket, DotNet, ...). No branching belongs here.
/// Contract-tested against the real `dotnet nuget push` and a folder feed.
/// </summary>
public interface INugetPushCli
{
    void Push(IReadOnlyCollection<AbsolutePath> packages, string? feed, string? token);
}
