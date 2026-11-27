using System.Diagnostics.CodeAnalysis;
using Nuke.Common.IO;
using Nuke.Common.Tools.DotNet;

namespace Nuke.Playbook.Paket.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class PaketCli : IPaketCli
{
    public void Pack(AbsolutePath packageDirectory, string? configuration, IReadOnlyDictionary<string, string> specificVersions)
    {
        // dependencies take the paket.lock version as their minimum, and the upper bound from their paket.dependencies
        // constraint (~> major, say) - rather than --lock-dependencies, which pins every one to exactly the locked version.
        // The arguments are an interpolated string so Nuke builds them and quotes a directory with a space in its path; it
        // refuses an empty raw value, hence a call without the specific versions.
        if (specificVersions.Count == 0)
        {
            DotNetTasks.DotNet($"paket pack --minimum-from-lock-file --interproject-references keep-major --build-config {configuration} --include-referenced-projects {packageDirectory}");
            return;
        }

        var specificVersionArgs = string.Join(' ', specificVersions.Select(pv => $"--specific-version {pv.Key} {pv.Value}"));
        DotNetTasks.DotNet($"paket pack --minimum-from-lock-file --interproject-references keep-major --build-config {configuration} --include-referenced-projects {specificVersionArgs:r} {packageDirectory}");
    }
}
