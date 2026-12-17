using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;

namespace OneTwoPunch.Core.Tests;

public sealed class AstrologianHealingTests
{
    private static RotationSession Session() => new(JobRegistry.Create(33)!,
        new RotationSettings { UseOpener = false, SuggestionHoldSeconds = 0 });

    [Fact]
    public void DivinationTakesTheFirstWeaveAheadOfLucidAndCards()
    {
        var actions = new FakeActionState().Resolving(37019, 37023);
        var snapshot = new SnapshotBuilder().Job(33).Mp(3000).Gcd(1.6f).Build();
        Assert.Equal(16552u, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }

    [Fact]
    public void DamageButtonPlacesStarAndDetonatesItOnlyAfterMaturing()
    {
        var session = Session();
        var actions = new FakeActionState().OnCooldown(16552, 90);
        var snapshot = new SnapshotBuilder().Job(33).Gcd(1.6f).Build();
        Assert.Equal(7439u, session.Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);

        actions.OnCooldown(7439, 40).OnCooldown(37017, 30);
        snapshot.SelfStatuses = [new StatusEntry(1224, 5f, 1)];
        Assert.NotEqual(8324u, session.Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new StatusEntry(1248, 8f, 1)];
        Assert.Equal(8324u, session.Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }

    [Theory]
    [InlineData(RotationMode.Extra1, 100, 3614u, 3610u)]
    [InlineData(RotationMode.Extra1, 20, 3614u, 3594u)]
    [InlineData(RotationMode.Extra2, 100, 37028u, 3595u)]
    [InlineData(RotationMode.Extra3, 100, 7445u, 3600u)]
    [InlineData(RotationMode.Extra4, 100, 16553u, 37030u)]
    [InlineData(RotationMode.Extra4, 50, 0u, 3601u)]
    public void HealButtonsPreferAvailableAbilitiesEvenWhenTheGcdIsReady(
        RotationMode mode, byte level, uint ability, uint fallback)
    {
        var actions = new FakeActionState().Resolving(37021, 37028).Resolving(37022, 7445)
            .OnCooldown(16556, 20).OnCooldown(3613, 30);
        var snapshot = new SnapshotBuilder().Job(33).Level(level).Gcd(0).Build();
        var session = Session();
        Assert.Equal(ability == 0 ? fallback : ability, session.Resolve(mode, snapshot, actions).Action.Id);

        if (ability != 0)
            actions.OnCooldown(ability, 30);
        Assert.Equal(fallback, session.Resolve(mode, snapshot, actions).Action.Id);
    }

    [Fact]
    public void PreparedGroupHealsAreConsumedBeforeHelios()
    {
        var snapshot = new SnapshotBuilder().Job(33).Gcd(0)
            .Buff(2718).Buff(1891).Buff(1248).Build();
        var actions = new FakeActionState();
        var session = Session();
        Assert.Equal(25875u, session.Resolve(RotationMode.Extra3, snapshot, actions).Action.Id);
        actions.OnCooldown(25875, 30);
        Assert.Equal(16558u, session.Resolve(RotationMode.Extra3, snapshot, actions).Action.Id);
        actions.OnCooldown(16558, 30);
        Assert.Equal(8324u, session.Resolve(RotationMode.Extra3, snapshot, actions).Action.Id);
    }

    [Fact]
    public void LadyAndEwerAreStillSpentOnTheDamageButton()
    {
        var snapshot = new SnapshotBuilder().Job(33).Gcd(1.6f).Build();
        var actions = new FakeActionState().OnCooldown(16552, 90).OnCooldown(7439, 40)
            .Resolving(37022, 7445).Resolving(37021, 37028);
        Assert.Equal(7445u, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        actions.OnCooldown(7445, 30);
        Assert.Equal(37028u, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }
}
