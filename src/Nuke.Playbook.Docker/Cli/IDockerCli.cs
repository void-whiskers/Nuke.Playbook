using Nuke.Playbook.Component;
using Nuke.Playbook.Docker.Actions;

namespace Nuke.Playbook.Docker.Cli;

/// <summary>
/// Thin wrapper over the real `docker`/`docker buildx` CLI calls IDocker's targets make.
/// Implementations just prepare and invoke the real tool - no branching/decision logic belongs
/// here. Contract-tested against the real docker and a throwaway registry.
/// </summary>
public interface IDockerCli
{
    void Login(string username, string token, string registryName);

    /// <summary>
    /// Builds and loads (not pushed) every action of every image - used for both base images and
    /// application images, which share identical build flags; resolveLocalBase is only meaningful
    /// for application images (base images pass null/omit it).
    /// </summary>
    void BuildAndLoad<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null) where T : DockerImage;

    /// <summary>
    /// Builds and pushes (not loaded) every action of every image, for publishing. An application image is
    /// rebuilt here, so it needs the same resolveLocalBase as when it was built and loaded.
    /// </summary>
    void BuildAndPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase = null) where T : DockerImage;

    /// <summary>
    /// Gives the image in the registry more tags, without pulling it: the registry ends up with the same image (same digest, and
    /// whatever is attached to it - the provenance attestation a build pushes) under every one of the tags.
    /// </summary>
    void Retag(string sourceImage, IReadOnlyCollection<string> targetImages);

    void Pull(string image);
    void Tag(string sourceImage, string targetImage);
    void Push(string image);
}
