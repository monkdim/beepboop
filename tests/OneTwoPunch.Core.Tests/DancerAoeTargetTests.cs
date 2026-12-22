using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Dancer;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Dancer.DancerActions;

namespace OneTwoPunch.Core.Tests;

public sealed class DancerAoeTargetTests
{
    private static RotationSession Session() => new(JobRotationBase.Create<DancerRotation>(),
        new RotationSettings { UseOpener = false, SuggestionHoldSeconds = 0 });
    private static FakeActionState Filler() => new FakeActionState().OnCooldown(A.StandardStep.Id, 20)
        .OnCooldown(A.TechnicalStep.Id, 90).OnCooldown(A.Devilment.Id, 90).OnCooldown(A.Flourish.Id, 45);

    [Theory]
    [InlineData(30, 0u, 16007u, 1.8f, 0, 1)]
    [InlineData(66, 1820u, 16009u, 1.8f, 0, 0)]
    [InlineData(86, 2699u, 25791u, 1.8f, 0, 0)]
    [InlineData(76, 0u, 16005u, 0f, 80, 0)]
    [InlineData(90, 2700u, 25792u, 0f, 0, 0)]
    [InlineData(92, 3867u, 36983u, 0f, 0, 0)]
    [InlineData(100, 3869u, 36985u, 0f, 50, 0)]
    public void EveryTargetedAoEFollowupCanUseAnAvailableFallbackRecipient(
        byte level, uint buff, uint expected, float gcd, byte esprit, byte feathers)
    {
        var snapshot = new SnapshotBuilder().Job(38).Level(level).Enemies(6).Gcd(gcd)
            .Buff(A.StandardFinishBuff.Id, 50).Gauge(s =>
            {
                s.HasTarget = false;
                s.TargetIsHostile = false;
                s.InDowntime = true;
                s.Gauges.Dancer.Esprit = esprit;
                s.Gauges.Dancer.Feathers = feathers;
            });
        if (buff != 0)
            snapshot.Buff(buff);
        var state = snapshot.Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.Aoe, state, Filler()).Action.Id);
        Assert.NotEqual(expected, Session().Resolve(RotationMode.SingleTarget, state, Filler()).Action.Id);
        // No usable recipient: the native readiness gate must prevent this attack.
        Assert.NotEqual(expected, Session().Resolve(RotationMode.Aoe, state, Filler().Unusable(expected)).Action.Id);
    }

    [Theory]
    [InlineData(1, 15989u, 0u)]
    [InlineData(2, 15990u, 15989u)]
    [InlineData(14, 15990u, 15989u)]
    public void TargetlessAoEButtonAlsoHandlesTheComboBeforeWindmillUnlocks(byte level, uint expected, uint combo)
    {
        var snapshot = new SnapshotBuilder().Job(38).Level(level).Enemies(3).Combo(combo).Gauge(s =>
        {
            s.HasTarget = false;
            s.TargetIsHostile = false;
            s.InDowntime = true;
        }).Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.Aoe, snapshot, Filler()).Action.Id);
    }

    [Fact]
    public void FallbackCoversOnlyEnemyTargetedDamage()
    {
        var expected = new[] { A.Cascade, A.Fountain, A.ReverseCascade, A.Fountainfall,
            A.FanDance, A.FanDanceIII, A.FanDanceIV, A.SaberDance,
            A.StarfallDance, A.LastDance, A.DanceOfTheDawn }.Select(a => a.Id).ToHashSet();
        foreach (var action in A.All)
            Assert.Equal(expected.Contains(action.Id), DancerEnemyTarget.IsTargetedDamage(action.Id));
    }

    [Fact]
    public void NoExtraFeathersAreSpentWhileFanThreeIsWaitingForItsFallbackTarget()
    {
        var snapshot = new SnapshotBuilder().Job(38).Enemies(4).Gcd(1.8f).Buff(A.StandardFinishBuff.Id, 50)
            .Buff(A.ThreefoldFanDance.Id).Gauge(s =>
            {
                s.HasTarget = false;
                s.TargetIsHostile = false;
                s.InDowntime = true;
                s.Gauges.Dancer.Feathers = 4;
            }).Build();
        Assert.Equal(A.FanDanceIII.Id, Session().Resolve(RotationMode.Aoe, snapshot, Filler()).Action.Id);
        var blocked = Session().Resolve(RotationMode.Aoe, snapshot, Filler().Unusable(A.FanDanceIII.Id));
        Assert.NotEqual(A.FanDanceII.Id, blocked.Action.Id);
    }
}
