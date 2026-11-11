using AwesomeAssertions;
using Nuke.Playbook.Extension;
using Target = Nuke.Common.Target;

namespace Nuke.Playbook.Tests.Extension;

public class TargetGraphStateTests
{
    private static readonly Target _boot = definition => definition;

    private static readonly Target _setup = definition => definition;

    [Fact]
    public void HasSubTargets_IsFalseUntilTheTargetIsExtended()
    {
        var state = new TargetGraphState();

        state.HasSubTargets(_boot).Should().BeFalse();
    }

    [Fact]
    public void HasSubTargets_IsTrueOnceTheTargetIsExtended_AndOnlyForThatTarget()
    {
        var state = new TargetGraphState();

        state.Extended(_boot);

        state.HasSubTargets(_boot).Should().BeTrue();
        state.HasSubTargets(_setup).Should().BeFalse();
    }

    [Fact]
    public void Voidable_OnItsOwn_DoesNotChangeWhetherATargetHasSubTargets()
    {
        var state = new TargetGraphState();
        state.Extended(_boot);

        state.Voidable(_boot);

        state.HasSubTargets(_boot).Should().BeTrue();
    }

    [Fact]
    public void Prevent_OnAVoidableTarget_StopsItHavingSubTargets()
    {
        var state = new TargetGraphState();
        state.Extended(_boot);
        state.Voidable(_boot);

        state.Prevent(_boot);

        state.HasSubTargets(_boot).Should().BeFalse();
    }

    [Fact]
    public void Prevent_OnATargetThatIsNotVoidable_Throws()
    {
        var state = new TargetGraphState();
        state.Extended(_boot);

        var act = () => state.Prevent(_boot);

        act.Should().Throw<InvalidOperationException>().WithMessage("*not allowed to be voided*");
        state.HasSubTargets(_boot).Should().BeTrue();
    }
}
