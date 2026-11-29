using System.Diagnostics.CodeAnalysis;
using Octopus.Client;

namespace Nuke.Playbook.Octopus.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class OctopusApiClientFactory : IOctopusApiClientFactory
{
    private readonly Lazy<OctopusServerEndpoint> _endpoint;
    private readonly IOctopusSettingsProvider _octopusSettingsProvider;

    public OctopusApiClientFactory(IOctopusSettingsProvider octopusSettingsProvider)
    {
        this._octopusSettingsProvider = octopusSettingsProvider;
        this._endpoint = new Lazy<OctopusServerEndpoint>(() =>
        {
            var settings = this._octopusSettingsProvider.Settings;
            return new OctopusServerEndpoint(settings.OctopusUrl, settings.OctopusToken);
        });
    }

    public Task<IOctopusAsyncClient> GetClientAsync() => OctopusAsyncClient.Create(this._endpoint.Value);
}
