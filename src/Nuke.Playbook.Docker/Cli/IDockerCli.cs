using Nuke.Common.IO;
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

    /// <summary>Writes the image from the local docker to an archive file (`docker save`).</summary>
    void Save(string image, AbsolutePath archive);

    /// <summary>
    /// Writes the CycloneDX software bill of materials of a saved image to <paramref name="outputFile"/>, naming and versioning the image in it. Made by the
    /// official Syft image, pinned by digest, run with the files' folder mounted: the docker daemon is never exposed to it.
    /// Only packages are listed, not every file they own (those are most of what a scan finds, and none of what a consumer of the bill reads); the application in
    /// an application image is listed with the rest, so the bill of the image is complete on its own.
    /// The document is CycloneDX 1.6.
    /// </summary>
    void GenerateSbom(AbsolutePath archive, AbsolutePath outputFile, string name, string version);
    void Tag(string sourceImage, string targetImage);
    void Push(string image);
}
