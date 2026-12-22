using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Dancer;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Dancer.DancerActions;

namespace OneTwoPunch.Core.Tests;

public sealed class DancerLevelSyncTests
{
    private static RotationSession Session(bool fallback = false) => new(JobRotationBase.Create<DancerRotation>(),
        new RotationSettings { UseOpener = false, SuggestionHoldSeconds = 0, AoeFallsBackToSingleTarget = fallback });
    private static FakeActionState Filler() => new FakeActionState().OnCooldown(A.StandardStep.Id, 20)
        .OnCooldown(A.TechnicalStep.Id, 90).OnCooldown(A.Devilment.Id, 90).OnCooldown(A.Flourish.Id, 45);
    private static SnapshotBuilder Snapshot(byte level) => new SnapshotBuilder().Job(38).Level(level)
        .Enemies(6).Buff(A.StandardFinishBuff.Id, 50);
    private static CombatSnapshot Targetless(byte level) => Snapshot(level).Gauge(s =>
    {
        s.HasTarget = false;
        s.TargetIsHostile = false;
        s.InDowntime = true;
    }).Build();

    public static IEnumerable<object[]> EveryLevel()
    {
        for (byte level = 1; level <= 100; level++)
            foreach (var mode in new[] { RotationMode.SingleTarget, RotationMode.Aoe })
                yield return [level, mode];
    }

    [Theory]
    [MemberData(nameof(EveryLevel))]
    public void ComboAndAvailableProcsRespectEverySyncedLevel(byte level, RotationMode mode)
    {
        var area = mode == RotationMode.Aoe && level >= 15;
        var starter = area ? A.Windmill : A.Cascade;
        var combo = area && level >= 25 ? A.Bladeshower : !area && level >= 2 ? A.Fountain : starter;
        var symmetry = area && level >= 35 ? A.RisingWindmill : !area && level >= 20 ? A.ReverseCascade : combo;
        var flow = area && level >= 45 ? A.Bloodshower : !area && level >= 40 ? A.Fountainfall : combo;
        var snapshot = Snapshot(level).Build();
        var session = Session();
        Assert.Equal(starter.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
        snapshot.LastComboAction = starter.Id;
        snapshot.ComboTimeRemaining = 20;
        Assert.Equal(combo.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.SilkenSymmetry.Id, 25, 1)];
        Assert.Equal(symmetry.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.SilkenFlow.Id, 25, 1)];
        Assert.Equal(flow.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
    }

    [Fact]
    public void RecordedLevel40PackAdvancesWithoutAnyEnemySelected()
    {
        // 01:05-01:23: combat, 1-6 enemies nearby, target-derived downtime, saved feathers.
        var snapshot = Targetless(40);
        snapshot.Gauges.Dancer.Feathers = 2;
        var session = Session();
        var actions = Filler();
        Assert.Equal(A.Windmill.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.LastComboAction = A.Windmill.Id;
        snapshot.ComboTimeRemaining = 20;
        Assert.Equal(A.Bladeshower.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 45, 1), new(A.SilkenSymmetry.Id, 28, 1)];
        Assert.Equal(A.RisingWindmill.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.LastComboAction = A.Bladeshower.Id;
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.SilkenFlow.Id, 28, 1)];
        Assert.Equal(A.Windmill.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.LastComboAction = A.Windmill.Id;
        Assert.Equal(A.Bladeshower.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
    }

    [Theory]
    [InlineData(15, 15993u, 15993u, 15993u)]
    [InlineData(24, 15993u, 15993u, 15993u)]
    [InlineData(25, 15994u, 15994u, 15994u)]
    [InlineData(34, 15994u, 15994u, 15994u)]
    [InlineData(35, 15994u, 15995u, 15994u)]
    [InlineData(40, 15994u, 15995u, 15994u)]
    [InlineData(44, 15994u, 15995u, 15994u)]
    [InlineData(45, 15994u, 15995u, 15996u)]
    [InlineData(59, 15994u, 15995u, 15996u)]
    [InlineData(100, 15994u, 15995u, 15996u)]
    public void AoEAndProcsWorkTargetlessAcrossUnlockBoundaries(byte level, uint combo, uint symmetry, uint flow)
    {
        var snapshot = Targetless(level);
        var session = Session();
        var actions = Filler();
        snapshot.LastComboAction = A.Windmill.Id;
        snapshot.ComboTimeRemaining = 20;
        Assert.Equal(combo, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.SilkenSymmetry.Id, 20, 1)];
        Assert.Equal(symmetry, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.SilkenFlow.Id, 20, 1)];
        Assert.Equal(flow, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
    }

    [Theory]
    [InlineData(29, 15993u)]
    [InlineData(30, 16007u)]
    [InlineData(40, 16007u)]
    [InlineData(49, 16007u)]
    [InlineData(50, 16008u)]
    [InlineData(59, 16008u)]
    public void AoEUsesFanDanceOneUntilFanDanceTwoUnlocks(byte level, uint expected)
    {
        var snapshot = Snapshot(level).Gcd(1.8f).Gauge(s => s.Gauges.Dancer.Feathers = 2).Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.Aoe, snapshot, Filler()).Action.Id);
    }

    [Theory]
    [InlineData(40, 15993u)]
    [InlineData(50, 16008u)]
    [InlineData(59, 16008u)]
    public void MissingFallbackRecipientStillAllowsSelfCenteredFanOnly(byte level, uint expected)
    {
        var snapshot = Targetless(level);
        snapshot.GcdRemaining = 1.8f;
        snapshot.Gauges.Dancer.Feathers = 2;
        Assert.Equal(expected, Session().Resolve(RotationMode.Aoe, snapshot, Filler().Unusable(A.FanDance.Id)).Action.Id);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(49)]
    public void AoEWeavesFanOneWhenNearbyFallbackMakesItUsable(byte level)
    {
        var snapshot = Targetless(level);
        snapshot.GcdRemaining = 1.8f;
        snapshot.Gauges.Dancer.Feathers = 2;
        Assert.Equal(A.FanDance.Id, Session().Resolve(RotationMode.Aoe, snapshot, Filler()).Action.Id);
        Assert.NotEqual(A.FanDance.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, Filler()).Action.Id);
    }

    [Fact]
    public void FanFallbackChoosesNearestAliveHostileWithinWindmillRange()
    {
        DancerEnemyCandidate[] candidates =
        [
            new(10, 0.5f, false, true, false),
            new(11, 1f, true, true, true),
            new(12, 1.1f, true, false, false),
            new(13, 7f, true, true, false),
            new(14, 4f, true, true, false),
            new(15, 2f, true, true, false),
        ];
        Assert.Equal(15ul, DancerEnemyTarget.Choose(candidates));
    }

    [Theory]
    [InlineData(0ul, 1f)]
    [InlineData(0xE0000000ul, 1f)]
    [InlineData(1ul, -1f)]
    [InlineData(1ul, 5.1f)]
    [InlineData(1ul, float.NaN)]
    [InlineData(1ul, float.PositiveInfinity)]
    public void InvalidOrDistantCandidatesNeverBecomeFanTargets(ulong id, float distance)
    {
        Assert.Equal(0ul, DancerEnemyTarget.Choose([new(id, distance, true, true, false)]));
    }

    [Fact]
    public void TargetChoiceIsStableAtEqualDistanceAndRechecksVanishedTargets()
    {
        Assert.Equal(1ul, DancerEnemyTarget.Choose([new(2, 5f, true, true, false), new(1, 5f, true, true, false)]));
        Assert.Equal(2ul, DancerEnemyTarget.Choose([new(1, 2f, true, true, true), new(2, 3f, true, true, false)]));
        Assert.Equal(0ul, DancerEnemyTarget.Choose([]));
    }

    [Fact]
    public void StandardDanceStartsAmongEnemiesDespiteTargetDerivedDowntime()
    {
        Assert.Equal(A.StandardStep.Id, Session().Resolve(RotationMode.Aoe, Targetless(40), new FakeActionState()).Action.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneNearbyEnemyDoesNotSwitchToUnusableSingleTargetCombo(bool unavailableSelectedTarget)
    {
        var snapshot = Targetless(40);
        snapshot.HasTarget = unavailableSelectedTarget;
        snapshot.TargetIsHostile = unavailableSelectedTarget;
        snapshot.EnemiesInAoeRange = 1;
        snapshot.LastComboAction = A.Windmill.Id;
        snapshot.ComboTimeRemaining = 20;
        Assert.Equal(A.Bladeshower.Id, Session(true).Resolve(RotationMode.Aoe, snapshot, Filler()).Action.Id);
    }

    [Fact]
    public void EmptyRoomDoesNotSpendDamageCooldowns()
    {
        var snapshot = Targetless(100);
        snapshot.EnemiesInAoeRange = 0;
        snapshot.GcdRemaining = 1.8f;
        snapshot.Gauges.Dancer.Feathers = 4;
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.TechnicalFinishBuff.Id, 15, 1)];
        var suggestion = Session().Resolve(RotationMode.Aoe, snapshot, new FakeActionState());
        Assert.Equal(A.Windmill.Id, suggestion.Action.Id);
        Assert.Equal("nothing to suggest", suggestion.Note);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FriendlyOrUnavailableSelectedTargetDoesNotBlockSelfCenteredCombo(bool hostile)
    {
        var snapshot = Targetless(40);
        snapshot.HasTarget = true;
        snapshot.TargetIsHostile = hostile;
        snapshot.LastComboAction = A.Windmill.Id;
        snapshot.ComboTimeRemaining = 20;
        Assert.Equal(A.Bladeshower.Id, Session().Resolve(RotationMode.Aoe, snapshot, Filler()).Action.Id);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(25)]
    [InlineData(35)]
    [InlineData(40)]
    [InlineData(45)]
    [InlineData(50)]
    [InlineData(59)]
    public void LowLevelStandardDanceStillCompletesWithoutSelectedTarget(byte level)
    {
        var snapshot = Targetless(level);
        snapshot.Gauges.Dancer.Dancing = true;
        snapshot.Gauges.Dancer.NextStep = A.Pirouette.Id;
        snapshot.SelfStatuses = [new(A.StandardStepBuff.Id, 15, 1)];
        var actions = new FakeActionState().Resolving(A.StandardStep.Id, A.DoubleStandardFinish.Id);
        var session = Session();
        Assert.Equal(A.Pirouette.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.Gauges.Dancer.CompletedSteps = 1;
        snapshot.Gauges.Dancer.NextStep = A.Emboite.Id;
        Assert.Equal(A.Emboite.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.Gauges.Dancer.CompletedSteps = 2;
        snapshot.Gauges.Dancer.NextStep = 15998; // Live gauge sentinel in the recording.
        Assert.Equal(A.DoubleStandardFinish.Id, session.Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
    }
}
