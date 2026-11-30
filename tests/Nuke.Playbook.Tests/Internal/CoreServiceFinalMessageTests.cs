using System.IO.Abstractions;
using AwesomeAssertions;
using Nuke.Playbook.Component;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.File.Registry;
using Nuke.Playbook.Internal;
using Nuke.Playbook.Internal.Retry;
using Nuke.Playbook.TestHelpers.Fakes;
using Nuke.Playbook.Versioning;
using SimpleInjector;
using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Tests.Internal;

// The banner a build ends with: the gallery's art for the kind of build, then its title and version.
public sealed class CoreServiceFinalMessageTests : IDisposable
{
    private readonly FakeBuildContext _buildContext = new() { Gallery = new NamedGallery(), Title = "My Build" };
    private readonly Container _container = new();
    private readonly FakeBuildEnvironment _environment = new();
    private readonly FileRegistry _fileRegistry = new(new FileSystem());

    public void Dispose()
    {
        this._fileRegistry.Dispose();
        this._container.Dispose();
    }

    private string FinalMessage()
    {
        new CoreService(this._environment, this._buildContext, new BuildComponentRegistry(this._container), this._fileRegistry, new FakeGitClient(), new FileSystem(), new FakeGithubClient(), new TransientRetryPolicy(TimeProvider.System)).SetFinalMessage();
        return this._environment.FinalMessage ?? string.Empty;
    }

    private void Building(BuildType buildType, string version) =>
        this._buildContext.SetBuildVersion(new VersionSet { Original = Version.Parse("1.0.0"), Updated = Version.Parse(version) }, buildType);

    [Theory]
    [InlineData(BuildType.Branch, "1.1.0-widget.1", "standard")]
    [InlineData(BuildType.ReleaseCandidate, "1.1.0-rc.1", "standard")]
    [InlineData(BuildType.VersioningPullRequest, "1.1.0-versioning", "release-notes")]
    [InlineData(BuildType.Release, "1.1.0", "release")]
    [InlineData(BuildType.Release, "1.1.1", "hotfix")]
    [InlineData(BuildType.HotFixBump, "1.1.1", "hotfix-create")]
    [InlineData(BuildType.MajorBump, "2.0.0", "major")]
    public void ASucceedingBuild_StartsWithTheArtOfItsType_AndEndsWithTheTitleAndVersion(BuildType buildType, string version, string art)
    {
        this.Building(buildType, version);

        var message = this.FinalMessage();

        message.Should().StartWith(art);
        message.Should().Contain($"v{version}");
    }

    [Fact]
    public void AFailingBuild_IsTheFailureArtAlone()
    {
        this.Building(BuildType.Release, "1.1.0");
        this._environment.IsSucceeding = false;

        this.FinalMessage().Should().Be("failure");
    }

    private sealed class NamedGallery : ArtGallery
    {
        public override string AsciiArt => "standard";

        public override string ReleaseAsciiArt => "release";

        public override string MajorBumpAsciiArt => "major";

        public override string HotfixBumpAsciiArt => "hotfix-create";

        public override string HotfixAsciiArt => "hotfix";

        public override string ReleaseNotesAsciiArt => "release-notes";

        public override string FailureAsciiArt => "failure";

        // no surprises: whether one came up would depend on the day and on a roll
        protected override string? Surprise(ArtContext context) => null;
    }
}
