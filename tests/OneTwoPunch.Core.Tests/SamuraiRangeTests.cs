using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Tests;

public sealed class SamuraiRangeTests
{
    private static RotationSession Session(byte level) =>
        new(JobRegistry.Create(34)!, new RotationSettings
        {
            UseOpener = level < 100,
            WeaveStyle = WeaveStyle.Double,
            // Keep the normal 150 ms suggestion hold, including on the return to melee.
        });

    private static FakeActionState Actions() => new FakeActionState()
        .Unusable(A.KaeshiNamikiri.Id).OnCooldown(A.Ikishoten.Id, 30);

    // The native range probe has said "out" for several seconds. The distance
    // is measured to the edge of the hitbox, which can disagree with that probe.
    private static SnapshotBuilder ProbeFailed(byte level, float distance) =>
        new SnapshotBuilder().Job(34).Level(level).At(60).OutOfRange(3)
            .Gauge(s => { s.TargetId = 42; s.TargetDistance = distance; });

    private static uint Next(RotationSession session, CombatSnapshot state, FakeActionState actions)
    {
        var next = session.Resolve(RotationMode.SingleTarget, state, actions);
        return next.IsIdle ? 0 : next.Action.Id;
    }

    [Theory]
    [InlineData(50, 0f)]   // Ifrit
    [InlineData(50, 0.74f)]
    [InlineData(80, 0f)]   // Shiva
    [InlineData(80, 1.97f)]
    [InlineData(80, 3f)]
    [InlineData(91, 3f)]
    [InlineData(92, 3f)]
    [InlineData(100, 0f)]
    public void InMeleeDespiteSustainedFalseProbe(byte level, float distance)
    {
        var state = ProbeFailed(level, distance).Build();
        var starter = level >= 92 ? A.Gyofu : A.Hakaze;
        Assert.Equal(starter.Id, Next(Session(level), state, Actions()));
    }

    [Theory]
    [InlineData(50, 0f)]
    [InlineData(80, 1.97f)]
    [InlineData(100, 3f)]
    public void RefusedStarterDoesNotMeanOutOfRange(byte level, float distance)
    {
        var state = ProbeFailed(level, distance).Build();
        var actions = Actions().Unusable(A.Hakaze.Id).Unusable(A.Gyofu.Id);
        Assert.NotEqual(A.Enpi.Id, Next(Session(level), state, actions));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(50)]
    [InlineData(80)]
    [InlineData(100)]
    public void EnpiOnlyAfterSustainedLossOfMeleeRange(byte level)
    {
        var session = Session(level);
        var state = ProbeFailed(level, 8).OutOfRange(0.2f).Build();
        var actions = Actions().Unusable(A.Hakaze.Id).Unusable(A.Gyofu.Id);
        Assert.NotEqual(A.Enpi.Id, Next(session, state, actions));
        state.OutOfRangeFor = 3;
        state.Now += 2.8;
        Assert.Equal(A.Enpi.Id, Next(session, state, actions));
    }

    [Fact]
    public void LevelSyncBelowFifteenRemovesEnpi()
    {
        var session = Session(50);
        var state = ProbeFailed(50, 8).Build();
        var actions = Actions().Unusable(A.Hakaze.Id);
        Assert.Equal(A.Enpi.Id, Next(session, state, actions));
        state.Level = 14;
        state.Now += 0.05;
        Assert.NotEqual(A.Enpi.Id, Next(session, state, actions));
    }

    [Theory]
    [InlineData(50, false)]
    [InlineData(80, true)]
    [InlineData(100, false)]
    public void ReturningToMeleeDropsEnpiImmediatelyEvenWhileMoving(byte level, bool probeRecovered)
    {
        var session = Session(level);
        var state = ProbeFailed(level, 8).Moving().Build();
        var actions = Actions().Unusable(A.Hakaze.Id).Unusable(A.Gyofu.Id);
        Assert.Equal(A.Enpi.Id, Next(session, state, actions));

        // Enpi remains usable. Holding its old suggestion would waste the press.
        state.Now += 0.05;
        state.TargetDistance = 0;
        state.TargetInRange = probeRecovered;
        actions.Usable(A.Hakaze.Id).Usable(A.Gyofu.Id);
        Assert.Equal(level >= 92 ? A.Gyofu.Id : A.Hakaze.Id, Next(session, state, actions));
    }

    [Fact]
    public void ReturningDuringLiveJinpuComboGoesStraightToGekko()
    {
        var session = Session(80);
        var state = ProbeFailed(80, 8).Moving().Combo(A.Jinpu.Id).Build();
        var actions = Actions().Unusable(A.Gekko.Id).Unusable(A.Hakaze.Id);
        Assert.Equal(A.Enpi.Id, Next(session, state, actions));
        state.Now += 0.05;
        state.TargetDistance = 0.74f;
        actions.Usable(A.Gekko.Id).Usable(A.Hakaze.Id);
        Assert.Equal(A.Gekko.Id, Next(session, state, actions));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoEnpiWithoutASelectedHostile(bool friendlySelected)
    {
        var state = ProbeFailed(80, 8).Build();
        state.HasTarget = friendlySelected;
        state.TargetIsHostile = false;
        if (!friendlySelected)
            state.TargetId = CombatSnapshot.NoTarget;
        Assert.NotEqual(A.Enpi.Id, Next(Session(80), state, Actions()));
    }

    [Fact]
    public void FailedRangeProbeDoesNotBlockTheMinuteMeikyoWeaveInMelee()
    {
        var state = ProbeFailed(50, 1.97f).Gcd(1.6f).Build();
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 1, 1);
        Assert.Equal(A.MeikyoShisui.Id, Next(Session(50), state, actions));
    }
}
