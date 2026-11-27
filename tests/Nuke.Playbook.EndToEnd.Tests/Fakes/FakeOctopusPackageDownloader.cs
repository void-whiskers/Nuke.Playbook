using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Nuke.Playbook.Nuget;
using Nuke.Playbook.Octopus;
using Nuke.Playbook.Octopus.Action;
using Nuke.Playbook.TestHelpers.Fakes;

namespace Nuke.Playbook.EndToEnd.Tests.Fakes;

/// <summary>Serves a minimal .nupkg for whatever package is asked for from a space's built-in feed, and records what was asked for.</summary>
internal sealed class FakeOctopusPackageDownloader : IPackageDownloader<OctopusFeed>
{
    public List<string> Downloaded { get; } = [];

    public Task<Stream> DownloadAsync(LibraryPromotion promotion)
    {
        var id = promotion.Artifact.NativeFullName;
        var space = ((DeploymentPackage)promotion.Artifact).Space;
        this.Downloaded.Add($"{space}/{id}.{promotion.Versions.VersionAtBuildTime}");
        FakeLog.Did("octopus feed", $"download {space}/{id} {promotion.Versions.VersionAtBuildTime}");
        return Task.FromResult(FakeNugetPackageDownloader.Nupkg(id, promotion.Versions.VersionAtBuildTime.ToString()));
    }
}
