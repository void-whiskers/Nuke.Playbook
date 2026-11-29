using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Nuke.Playbook.Nuget.Cli.Internal;

/// <summary>
/// Download adapter for a standard NuGet v3 feed - resolves the feed's "PackageBaseAddress/3.0.0"
/// resource (the flat-container endpoint packages are downloaded from) from its v3 service index once,
/// then reuses it for every package. Authenticates as Basic auth with the token as both username and
/// password - the convention GitHub Packages accepts for a PAT. Accepts either the bare feed url or one
/// already ending in index.json, since which form a feed url is configured as can vary.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
[SuppressMessage("Design", "CA1054", Justification = "Feed urls are plain strings throughout this codebase (e.g. DotNetNugetFeed), kept consistent here")]
[SuppressMessage("Reliability", "CA2000", Justification = "Deliberately long-lived for reuse across every download - matches official guidance to reuse rather than dispose-per-call HttpClient instances")]
internal sealed class NugetV3PackageDownloader : IPackageDownloader<NugetV3Feed>
{
    private readonly NugetFeedSettings _settings;

    private HttpClient? _client;
    private string? _packageBaseAddress;

    public NugetV3PackageDownloader(NugetFeedSettings settings)
    {
        this._settings = settings;
    }

    [SuppressMessage("Globalization", "CA1308", Justification = "NuGet v3 flat-container urls require lower-case package ids and versions")]
    public async Task<Stream> DownloadAsync(LibraryPromotion promotion)
    {
        var (feedUrl, token) = this._settings;
        if (string.IsNullOrWhiteSpace(feedUrl) || string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Nuget Feed and Token are required to download packages from the feed.");
        }

        this._client ??= CreateAuthenticatedClient(token);
        this._packageBaseAddress ??= await GetPackageBaseAddressAsync(this._client, feedUrl).ConfigureAwait(false);

        var packageId = promotion.Artifact.NativeFullName;
        var version = promotion.Versions.VersionAtBuildTime;

        var lowerId = packageId.ToLowerInvariant();
        var lowerVersion = version.ToString().ToLowerInvariant();
        var url = $"{this._packageBaseAddress}/{lowerId}/{lowerVersion}/{lowerId}.{lowerVersion}.nupkg";

        return await this._client.GetStreamAsync(new Uri(url)).ConfigureAwait(false);
    }

    private static HttpClient CreateAuthenticatedClient(string token)
    {
        var client = new HttpClient();
        var basicAuth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{token}:{token}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basicAuth);
        return client;
    }

    private static async Task<string> GetPackageBaseAddressAsync(HttpClient client, string feedUrl)
    {
        var indexUrl = feedUrl.EndsWith("index.json", StringComparison.OrdinalIgnoreCase)
            ? feedUrl
            : $"{feedUrl.TrimEnd('/')}/index.json";

        var index = await client.GetFromJsonAsync<JsonNode>(indexUrl).ConfigureAwait(false);

        var baseAddress = index?["resources"]?.AsArray()
            .FirstOrDefault(r => r?["@type"]?.GetValue<string>().StartsWith("PackageBaseAddress", StringComparison.OrdinalIgnoreCase) == true)?
            ["@id"]?.GetValue<string>();

        if (baseAddress == null)
        {
            throw new InvalidOperationException($"Feed at '{indexUrl}' has no PackageBaseAddress resource - is it a NuGet v3 feed?");
        }

        return baseAddress.TrimEnd('/');
    }
}
