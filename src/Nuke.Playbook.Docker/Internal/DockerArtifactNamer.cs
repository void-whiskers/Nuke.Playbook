using System.Diagnostics.CodeAnalysis;

namespace Nuke.Playbook.Docker.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class DockerArtifactNamer : IDockerArtifactNamer
{
    private readonly IDockerSettingsProvider _dockerSettingsProvider;

    public DockerArtifactNamer(IDockerSettingsProvider dockerSettingsProvider)
    {
        this._dockerSettingsProvider = dockerSettingsProvider;
    }

    [SuppressMessage("Globalization", "CA1308", Justification = "Docker repository names must be lower-case; this is a requirement of the registry, not a normalisation")]
    public DockerArtifactName NameFor(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var nativeName = name.Replace('.', '-').ToLowerInvariant();

        // A build with no docker settings (a local build with no docker available) still plans its images, and lists them in its release notes, so
        // it names them by their own name. Nothing builds or pushes under that name: every docker target needs the settings, and switching docker on
        // without them fails the build at boot.
        if (this._dockerSettingsProvider.ConfiguredSettings is not { } settings)
        {
            return new DockerArtifactName(nativeName, nativeName, nativeName, string.Empty);
        }

        var nativeFullName = $"{settings.RepositoryName}/{nativeName}";
        var fullyQualifiedName = $"{settings.RegistryName}/{nativeFullName}";

        return new DockerArtifactName(nativeName, nativeFullName, fullyQualifiedName, settings.Org);
    }
}
