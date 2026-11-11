namespace Nuke.Playbook.Docker.Internal;

internal sealed class DockerSettingsProvider : IDockerSettingsProvider
{
    private readonly DockerSettings? _settings;

    public DockerSettingsProvider(DockerSettings? settings)
    {
        this._settings = settings;
    }

    public DockerSettings? ConfiguredSettings => this._settings;

    public DockerSettings Settings =>
        this._settings ?? throw new InvalidOperationException(
            "Docker Setup has not been performed - registry/org are only configured when running in " +
            "CI, with --localDockerPush, or locally when docker is available.");
}
