using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Model;
using Xunit;

namespace OneTwoPunch.Core.Tests;

public sealed class WeaponStowTests
{
    private static readonly ActionRef Global = new(1, "Global", ActionKind.Gcd);
    private static readonly ActionRef Weave = new(2, "Weave", ActionKind.OGcd);

    [Theory]
    [InlineData(19u)]
    [InlineData(33u)]
    [InlineData(31u)]
    public void StowsOnceInAGapAndRearmsOnlyAfterAnotherAction(uint job)
    {
        var stow = new WeaponStow();
        var snapshot = new SnapshotBuilder().Job(job).At(1).Gcd(1.5f).Build();
        var suggestion = new Suggestion(Global);
        Assert.False(stow.ShouldStow(snapshot, suggestion, false));

        stow.ActionUsed(0);
        Assert.True(stow.ShouldStow(snapshot, suggestion, false));
        stow.Reset();
        Assert.False(stow.ShouldStow(snapshot, suggestion, false));

        stow.ActionUsed(1);
        snapshot.Now = 2;
        Assert.True(stow.ShouldStow(snapshot, suggestion, false));
    }

    [Theory]
    [InlineData(true, 0f, 1.5f, false, false, false)]
    [InlineData(false, 0.3f, 1.5f, false, false, false)]
    [InlineData(false, 0f, 0.5f, false, false, false)]
    [InlineData(false, 0f, 0f, false, false, false)]
    [InlineData(false, 0f, 1.5f, true, false, false)]
    [InlineData(false, 0f, 1.5f, false, true, false)]
    [InlineData(false, 0f, 1.5f, false, false, true)]
    public void WaitsForCastingAnimationsWeavesPotionsAndQueuedActions(
        bool casting, float animationLock, float gcd, bool queued, bool weave, bool potion)
    {
        var stow = new WeaponStow();
        stow.ActionUsed(0);
        var snapshot = new SnapshotBuilder().At(1).Casting(casting).AnimationLock(animationLock).Gcd(gcd).Build();
        var suggestion = new Suggestion(weave ? Weave : Global) { PotionPrompt = potion };
        Assert.False(stow.ShouldStow(snapshot, suggestion, queued));
    }

    [Fact]
    public void WaitsForTheActionStateToArrive()
    {
        var stow = new WeaponStow();
        stow.ActionUsed(1);
        Assert.False(stow.ShouldStow(new SnapshotBuilder().At(1.05).Gcd(2f).Build(),
            new Suggestion(Global), false));
    }
}
