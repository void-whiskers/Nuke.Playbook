#pragma warning disable MA0048 // File name must match type name: a set: the DockerImage hierarchy (base, application image) and the delegate that configures it are read together
using System.Diagnostics.CodeAnalysis;
using Nuke.Common.IO;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Docker.DockerFile;
using Nuke.Playbook.Versioning;

namespace Nuke.Playbook.Docker.Actions;

public delegate IDockerFileBuilder DockerImageConfiguration(DockerImage action, IDockerFileBuilder builder, VersionSet version);

public class ApplicationImage : DockerImage, IDeploymentArtifact
{
    public string? LocalBase { get; init; }
    public override string Type { get; } = nameof(ApplicationImage);
    public override bool HasProjectSbom => true;
}

public class BaseImage : DockerImage, ILibraryArtifact
{
    public override string Type { get; } = nameof(BaseImage);
}

public abstract class DockerImage : BuildArtifact
{
    public override string FriendlyType { get; } = nameof(DockerImage);
    public override string Emoji { get; } = "🐳";
    public required AbsolutePath DockerFile { get; init; }
    public required IReadOnlyCollection<string> Tags { get; init; } = [];
    public required IReadOnlyCollection<string> Labels { get; init; } = [];
    public required IReadOnlyCollection<string> BuildArgs { get; init; } = [];

    [SuppressMessage("Design", "CA1056", Justification = "Taken from the git remote and written into image labels as text, never navigated as a Uri")]
    public required string RepositoryUrl { get; init; }

    public DockerImageConfiguration Configuring { get; init; } = DefaultConfiguration;

    /// <summary>
    /// Computed once by IDockerArtifactNamer, by whichever IBuildComponent builds this instance
    /// (DockerComponent, DotnetComponent, SqlComponent), so this class stays plain data with no DI
    /// dependency of its own - a test can construct one with a literal DockerArtifactName and no
    /// container.
    /// </summary>
    public required DockerArtifactName ArtifactName { get; init; }

    public override string NativeName => this.ArtifactName.NativeName;
    public override string NativeFullName => this.ArtifactName.NativeFullName;
    public override string FullyQualifiedName => this.ArtifactName.FullyQualifiedName;
    public string Org => this.ArtifactName.Org;
    public AbsolutePath? RootDir { get; init; }

    public static DockerImageConfiguration DefaultConfiguration => (action, builder, version) =>
        builder
            .WithLabel($"org.{action.Org}.package.name={action.NativeName}")
            .WithLabel($"org.{action.Org}.package.version={version.VersionAtBuildTime}")
            .WithLabel($"org.opencontainers.image.source={action.RepositoryUrl}")
            .WithLabel($"org.opencontainers.image.url={action.RepositoryUrl}")
            .WithTag(version.VersionAtBuildTime);
}
