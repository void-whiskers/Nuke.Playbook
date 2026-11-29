using Octopus.Client;

namespace Nuke.Playbook.Octopus.Cli;

/// <summary>Replaces OctopusContext.GetOctopusClient() + its lazy OctopusServerEndpoint.</summary>
internal interface IOctopusApiClientFactory
{
    Task<IOctopusAsyncClient> GetClientAsync();
}
