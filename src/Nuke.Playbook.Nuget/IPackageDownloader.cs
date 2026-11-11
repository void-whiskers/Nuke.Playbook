namespace Nuke.Playbook.Nuget;

/// <summary>
/// The download step of promoting packages: fetches the .nupkg of a package at its current RC version from <typeparamref name="TFeed"/>.
/// "A NuGet feed" doesn't mean one protocol here, so there is one implementation per kind of feed
/// (<see cref="NugetV3Feed"/>, and the Octopus plugin's own feed type for Octopus's built-in feed, which is a proprietary
/// REST API with no v3 support), each registered under its own <c>IPackageDownloader&lt;TFeed&gt;</c>.
/// </summary>
public interface IPackageDownloader<TFeed>
{
    Task<Stream> DownloadAsync(LibraryPromotion promotion);
}
