using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Octopus;
using Nuke.Playbook.Octopus.Action;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Harness.Fakes;

/// <summary>
/// Serves a minimal .nupkg for whatever package is asked for from a space's built-in feed, and records what was asked for. A package that was pushed to that
/// space (<see cref="Feed"/> records what the build pushed) is served as it was pushed.
/// </summary>
internal sealed class FakeOctopusPackageDownloader : IPackageDownloader<OctopusFeed>
{
    public List<string> Downloaded { get; } = [];

    public FakeNugetPushCli? Feed { get; set; }

    public Task<Stream> DownloadAsync(LibraryPromotion promotion)
    {
        var id = promotion.Artifact.NativeFullName;
        var space = promotion.Artifact switch
        {
            DeploymentPackage package => package.Space,
            SbomDeploymentPackage package => package.Space,
            _ => throw new InvalidOperationException($"{id} is not a deployment package"),
        };
        var version = promotion.Versions.VersionAtBuildTime.ToString();
        this.Downloaded.Add($"{space}/{id}.{promotion.Versions.VersionAtBuildTime}");
        FakeLog.Did("octopus feed", $"download {space}/{id} {promotion.Versions.VersionAtBuildTime}");

        var pushed = this.Feed?.Pushed.Where(p => string.Equals(p.Key, $"{id}.{version}.nupkg", StringComparison.OrdinalIgnoreCase)).Select(p => p.Value).FirstOrDefault();
        return Task.FromResult<Stream>(pushed != null ? new MemoryStream(pushed) : FakeNugetPackageDownloader.Nupkg(id, version));
    }
}
