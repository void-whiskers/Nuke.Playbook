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
    /// Builds and loads (not pushed) every action of every image, the way an image is built to be pushed afterwards with <see cref="PushLoaded{T}"/>: it is built
    /// once, and what is pushed is what was built (and scanned). It carries a provenance attestation (source, commit, builder) when <paramref name="provenance"/>
    /// is set, which needs the containerd image store (<see cref="UsesContainerdImageStore"/>), and writes the build cache to the registry for the next build.
    /// An application image needs the same resolveLocalBase as <see cref="BuildAndLoad{T}"/>.
    /// </summary>
    void BuildAndLoadForPush<T>(IReadOnlyCollection<VersionedBuildItem<T>> images, Func<T, string?>? resolveLocalBase, bool provenance) where T : DockerImage;

    /// <summary>
    /// Pushes the images that were built and loaded, under every tag they were given. With the containerd image store the push includes the provenance attestation
    /// the image was built with. An image that was not built and loaded is not built here: the push fails.
    /// </summary>
    void PushLoaded<T>(IReadOnlyCollection<VersionedBuildItem<T>> images) where T : DockerImage;

    /// <summary>Whether the docker daemon keeps its images in the containerd image store, which is what keeps an image's attestations when it is loaded and pushed.</summary>
    bool UsesContainerdImageStore();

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
