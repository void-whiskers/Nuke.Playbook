using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Nuget.Cli.Internal;

/// <summary>Downloads from the feed of the software bills of materials, which is a standard NuGet v3 feed with a token of its own.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated by the plugin registration")]
internal sealed class SbomFeedPackageDownloader : IPackageDownloader<SbomFeed>
{
    private readonly NugetV3PackageDownloader _inner;

    public SbomFeedPackageDownloader(NugetFeedSettings settings)
    {
        this._inner = new NugetV3PackageDownloader(settings);
    }

    public Task<Stream> DownloadAsync(LibraryPromotion promotion) => this._inner.DownloadAsync(promotion);
}
