using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Nuke.Playbook.Component;
using Nuke.Playbook.Component.Actions;
using Nuke.Playbook.Customisation.Art;
using Nuke.Playbook.Meta;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Plugins.Tests;

// A plugin written outside this repository sees only what Nuke.Playbook makes public. Everything below is written against that surface alone - this project is
// given no access to the internals - so it fails to compile, or fails here, when something an extension author needs stops being public or stops working.
public class ExternalPluginTests
{
    private static ArtContext Context(ArtChoice choice, bool succeeding) =>
        new() { Choice = choice, Succeeding = succeeding, Now = DateTimeOffset.UnixEpoch, IsLocalBuild = true, BuildNumber = 0, Luck = 0.99 };

    [Fact]
    public void AComponent_ReadsItsTableAndTurnsItIntoAnAction()
    {
        var harness = new MetaHarness().With("widgets/gizmo/build.toml", "[widget]\nname = 'gizmo'\n");

        var outcome = harness.ParseOne("widgets/gizmo", new WidgetComponent());

        outcome.HasErrors.Should().BeFalse();
        outcome.Only<WidgetAction>().Name.Should().Be("gizmo");
    }

    [Fact]
    public void AComponent_CanReportATableThatIsNotValid()
    {
        var harness = new MetaHarness().With("widgets/blank/build.toml", "[widget]\nname = ''\n");

        var outcome = harness.ParseOne("widgets/blank", new WidgetComponent());

        outcome.Errors.Should().Equal("[widget] needs a 'name'");
        outcome.Of<WidgetAction>().Should().BeEmpty();
    }

    [Fact]
    public async Task AComponent_CanValidateAcrossEveryMetaFile()
    {
        var harness = new MetaHarness()
            .With("widgets/one/build.toml", "[widget]\nname = 'gizmo'\n")
            .With("widgets/two/build.toml", "[widget]\nname = 'gizmo'\n")
            .With("widgets/three/build.toml", "[widget]\nname = 'other'\n");

        var outcomes = (await harness.ParseAsync(new WidgetComponent())).ToDictionary(o => o.Name, StringComparer.Ordinal);

        outcomes["one"].Errors.Should().ContainSingle().Which.Should().Contain("more than once");
        outcomes["two"].Errors.Should().ContainSingle();
        outcomes["three"].HasErrors.Should().BeFalse();
    }

    [Fact]
    public async Task AMetaFileOnlyAnExternalComponentRecognises_IsBuiltIntoAnItem()
    {
        var harness = new MetaHarness().With("widgets/gizmo/build.toml", "[widget]\nname = 'gizmo'\n");

        var items = await harness.CreateBuildItemsAsync(new WidgetComponent());

        items.Should().ContainSingle().Which.Actions.OfType<WidgetAction>().Should().ContainSingle();
    }

    [Fact]
    public void AGallery_DerivedFromTheDefault_ReplacesOneArtAndKeepsTheRest()
    {
        var gallery = new ThemedGallery();

        gallery.Choose(Context(ArtChoice.Standard, succeeding: true)).Should().Be("themed");
        gallery.Choose(Context(ArtChoice.Release, succeeding: true)).Should().Be(gallery.ReleaseAsciiArt);
        gallery.Choose(Context(ArtChoice.Standard, succeeding: false)).Should().Be(gallery.FailureAsciiArt);
    }

    private sealed class WidgetAction : BuildAction
    {
        public override string Type => nameof(WidgetAction);

        public required string Name { get; init; }
    }

    private sealed class WidgetComponent : IBuildComponent, IValidateActions
    {
        public void CreateActions(MetaFileContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            var name = context.File.Data.Get("widget", table => table.GetString("name") ?? string.Empty);
            if (name == null)
            {
                return;
            }

            if (context.Require(!string.IsNullOrWhiteSpace(name), "[widget] needs a 'name'"))
            {
                context.AddAction(new WidgetAction { Name = name });
            }
        }

        public Task ValidateActionsAsync(BuildActionValidationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            var duplicates = context.GetAllActions<WidgetAction>().GroupBy(widget => widget.Action.Name, StringComparer.Ordinal).Where(group => group.Count() > 1);
            foreach (var widget in duplicates.SelectMany(group => group))
            {
                widget.Context.AddError($"The widget '{widget.Action.Name}' is defined more than once");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ThemedGallery : ArtGallery
    {
        public override string AsciiArt => "themed";

        protected override string? Surprise(ArtContext context) => null;
    }
}
