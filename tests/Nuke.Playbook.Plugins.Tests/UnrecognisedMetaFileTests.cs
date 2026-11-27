using System;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Playbook.Component;
using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.Paket;
using Nuke.Playbook.TestHelpers;
using Nuke.Playbook.TestHelpers.Fakes;
using Xunit;

namespace Nuke.Playbook.Plugins.Tests;

// A meta file that no plugin made anything of, and none complained about, fails the build - it is invalid however it came
// to be: a typo in 'contents' next to a table several plugins share, a table for a plugin not on the build definition, an
// empty file. Run through the build's own CreateBuildItems, over the real components.
public class UnrecognisedMetaFileTests
{
    private static IBuildComponent[] Components(MetaHarness h) =>
    [
        new DockerComponent(h.ImageResolver),
        new PaketComponent(),
        new DotnetComponent(
            new DotNetSettings { Configuration = "Release", DotnetTempDirectory = MetaHarness.Root / "t", NuGetPackageDirectory = MetaHarness.Root / "p", NuGetPromoteDirectory = MetaHarness.Root / "r" },
            null!,
            h.ImageResolver,
            h.FileSystem,
            new FakeBuildEnvironment { RootDirectory = MetaHarness.Root }),
    ];

    [Fact]
    public async Task ARepositoryWhereEveryMetaFileIsRecognised_BuildsItsItems()
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/Library").Fixture("Meta/Docker/BaseImage");

        (await h.CreateBuildItemsAsync(Components(h))).Should().HaveCount(2);
    }

    [Fact]
    public async Task ATypoInContentsNextToASharedTable_FailsTheBuildEvenWhenOtherMetaFilesAreFine()
    {
        // 'Weird' is not a docker kind, and the [docker] table is not the docker plugin's alone, so it cannot say so itself
        var h = new MetaHarness().Fixture("Meta/Dotnet/Library").Fixture("Meta/Docker/BaseImage")
            .Edit("src/Base/build.toml", t => t.Replace("BaseImage", "Weird", StringComparison.Ordinal));

        var act = () => h.CreateBuildItemsAsync(Components(h));

        await act.Should().ThrowAsync<Exception>().WithMessage("Some meta file contents are invalid*");
    }

    [Fact]
    public async Task AMetaFileWithNoTablesAtAll_FailsTheBuild()
    {
        var h = new MetaHarness().Fixture("Meta/Dotnet/Library").With("src/Empty/build.toml", string.Empty);

        var act = () => h.CreateBuildItemsAsync(Components(h));

        await act.Should().ThrowAsync<Exception>().WithMessage("Some meta file contents are invalid*");
    }

    [Fact]
    public async Task AMetaFileForAPluginThatIsNotOnTheBuild_FailsTheBuild()
    {
        // a database in a repository whose build definition has no sql plugin: nothing reads the [sql] table
        var h = new MetaHarness().Fixture("Meta/Dotnet/Library").Fixture("Meta/Sql/Database");

        var act = () => h.CreateBuildItemsAsync(Components(h));

        await act.Should().ThrowAsync<Exception>().WithMessage("Some meta file contents are invalid*");
    }
}
