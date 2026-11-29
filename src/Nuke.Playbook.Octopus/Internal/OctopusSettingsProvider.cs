namespace Nuke.Playbook.Octopus.Internal;

internal sealed class OctopusSettingsProvider : IOctopusSettingsProvider
{
    private readonly OctopusSettings? _settings;

    public OctopusSettingsProvider(OctopusSettings? settings)
    {
        this._settings = settings;
    }

    public OctopusSettings Settings =>
        this._settings ?? throw new InvalidOperationException(
            "Octopus Setup has not been performed - token/url are only configured when running in " +
            "CI or with --localOctopus.");
}
