using System.Collections.Immutable;
using AwesomeAssertions;
using Nuke.Common.IO;
using Nuke.Playbook.Changes;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Versioning;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Changes;

public class ComponentVersionExtensionsTests
{
    private static readonly AbsolutePath _itemFolder = (AbsolutePath)"/repo/src/SomeComponent";

    [Fact]
    public void ToComponentVersions_WithNoArtifacts_StillIncludesTheComponent()
    {
        // e.g. a plain DotNet assembly - versioned, but it never produces a package/image of its own
        var item = new VersionedBuildItem(ImmutableArray.Create<IBuildAction>(new FakeNonArtifact()))
        {
            ItemFolder = _itemFolder,
            Name = "SharedLibrary",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = new Version(1, 1, 0) },
        };

        var components = new[] { item }.ToComponentVersions(BuildType.Branch);

        components.Should().ContainSingle();
        var component = components.Single();
        component.Name.Should().Be("SharedLibrary");
        component.BaseVersion.Should().Be("1.0.0");
        component.UpdatedVersion.Should().Be("1.1.0");
        component.Artifacts.Should().BeEmpty();
    }

    [Fact]
    public void ToComponentVersions_WithArtifacts_MapsEachArtifact()
    {
        var item = new VersionedBuildItem(ImmutableArray.Create<IBuildAction>(
            new FakeBuildArtifact
            {
                Name = "Api",
                FriendlyType = "Docker",
                Emoji = "🐳",
                FullyQualifiedName = "myrepo/api:1.1.0",
            }))
        {
            ItemFolder = _itemFolder,
            Name = "Api",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = new Version(1, 1, 0) },
        };

        var components = new[] { item }.ToComponentVersions(BuildType.Branch);

        var component = components.Single();
        component.Artifacts.Should().ContainSingle();
        var artifact = component.Artifacts.Single();
        artifact.Type.Should().Be("Docker");
        artifact.Emoji.Should().Be("🐳");
        artifact.Reference.Should().Be("myrepo/api:1.1.0");
    }

    [Fact]
    public void ToComponentVersions_ExcludesItemsWithAnUnversionedAction()
    {
        var item = new VersionedBuildItem(ImmutableArray.Create<IBuildAction>(new FakeUnversioned()))
        {
            ItemFolder = _itemFolder,
            Name = "IgnoredComponent",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = null },
        };

        var components = new[] { item }.ToComponentVersions(BuildType.Branch);

        components.Should().BeEmpty();
    }

    [Fact]
    public void ToComponentVersions_WithMixOfArtifactAndArtifactLessComponents_IncludesBoth()
    {
        var withArtifact = new VersionedBuildItem(ImmutableArray.Create<IBuildAction>(
            new FakeBuildArtifact
            {
                Name = "Worker",
                FriendlyType = "Docker",
                Emoji = "🐳",
                FullyQualifiedName = "myrepo/worker:2.0.0",
            }))
        {
            ItemFolder = _itemFolder,
            Name = "Worker",
            Version = new VersionSet { Original = new Version(2, 0, 0), Updated = null },
        };

        var artifactLess = new VersionedBuildItem(ImmutableArray<IBuildAction>.Empty)
        {
            ItemFolder = _itemFolder,
            Name = "SharedLibrary",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = null },
        };

        var unversioned = new VersionedBuildItem(ImmutableArray.Create<IBuildAction>(new FakeUnversioned()))
        {
            ItemFolder = _itemFolder,
            Name = "IgnoredComponent",
            Version = new VersionSet { Original = new Version(1, 0, 0), Updated = null },
        };

        var components = new[] { withArtifact, artifactLess, unversioned }.ToComponentVersions(BuildType.Branch);

        components.Select(c => c.Name).Should().BeEquivalentTo("Worker", "SharedLibrary");
        components.Single(c => string.Equals(c.Name, "SharedLibrary", StringComparison.Ordinal)).Artifacts.Should().BeEmpty();
        components.Single(c => string.Equals(c.Name, "Worker", StringComparison.Ordinal)).Artifacts.Should().ContainSingle();
    }

    private sealed class FakeBuildArtifact : IBuildArtifact
    {
        public string Type => "Fake";
        public required string FriendlyType { get; init; }
        public required string Emoji { get; init; }
        public required string Name { get; init; }
        public string NativeName => this.Name;
        public string NativeFullName => this.Name;
        public required string FullyQualifiedName { get; init; }
        public bool HasProjectSbom => false;
    }

    private sealed class FakeUnversioned : IUnversioned
    {
        public string Type => "Fake";
    }

    private sealed class FakeNonArtifact : IBuildAction
    {
        public string Type => "Fake";
    }
}
