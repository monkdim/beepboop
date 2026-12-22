using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Dancer;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Dancer.DancerActions;

namespace OneTwoPunch.Core.Tests;

public sealed class DancerRotationTests
{
    private static RotationSession Session() => new(JobRotationBase.Create<DancerRotation>(),
        new RotationSettings { UseOpener = false, SuggestionHoldSeconds = 0 });
    private static SnapshotBuilder Snapshot(byte level = 100) => new SnapshotBuilder().Job(38)
        .Level(level).Enemies(3).Buff(A.StandardFinishBuff.Id, 50);
    private static FakeActionState Filler() => new FakeActionState()
        .OnCooldown(A.StandardStep.Id, 20).OnCooldown(A.TechnicalStep.Id, 60)
        .OnCooldown(A.Devilment.Id, 60).OnCooldown(A.Flourish.Id, 30);

    public static IEnumerable<object[]> LevelsAndModes()
    {
        for (byte level = 60; level <= 100; level++)
            foreach (var mode in new[] { RotationMode.SingleTarget, RotationMode.Aoe })
                yield return [level, mode];
    }

    [Theory]
    [MemberData(nameof(LevelsAndModes))]
    public void BothButtonsPrepareStandardThenCompleteEveryDanceAtEveryLevel(byte level, RotationMode mode)
    {
        var session = Session();
        var actions = new FakeActionState();
        var snapshot = new SnapshotBuilder().Job(38).Level(level).OutOfCombat().Build();
        Assert.Equal(A.StandardStep.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        snapshot.Gauges.Dancer.Dancing = true;
        snapshot.SelfStatuses = [new(A.StandardStepBuff.Id, 15, 1)];
        foreach (var step in new[] { A.Jete, A.Emboite })
        {
            snapshot.Gauges.Dancer.NextStep = step.Id;
            Assert.Equal(step.Id, session.Resolve(mode, snapshot, actions).Action.Id);
            snapshot.Gauges.Dancer.CompletedSteps++;
        }
        snapshot.Gauges.Dancer.NextStep = 0;
        actions.Resolving(A.StandardStep.Id, A.DoubleStandardFinish.Id);
        Assert.Equal(A.DoubleStandardFinish.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        snapshot.Gauges.Dancer = new();
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 60, 1)];
        snapshot.InCombat = true;
        actions.OnCooldown(A.StandardStep.Id, 20);
        if (level < 70)
        {
            Assert.Equal(mode == RotationMode.Aoe ? A.Windmill.Id : A.Cascade.Id,
                session.Resolve(mode, snapshot, actions).Action.Id);
            return;
        }
        Assert.Equal(A.TechnicalStep.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        snapshot.Gauges.Dancer.Dancing = true;
        snapshot.SelfStatuses = [new(A.TechnicalStepBuff.Id, 15, 1)];
        foreach (var step in new[] { A.Pirouette, A.Entrechat, A.Emboite, A.Jete })
        {
            snapshot.Gauges.Dancer.NextStep = step.Id;
            Assert.Equal(step.Id, session.Resolve(mode, snapshot, actions).Action.Id);
            snapshot.Gauges.Dancer.CompletedSteps++;
        }
        snapshot.Gauges.Dancer.NextStep = 0;
        actions.Resolving(A.TechnicalStep.Id, A.QuadrupleTechnicalFinish.Id);
        Assert.Equal(A.QuadrupleTechnicalFinish.Id, session.Resolve(mode, snapshot, actions).Action.Id);
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void ARefusedStepNeverFallsThroughToAnEarlyFinishOrDamageWeave(RotationMode mode)
    {
        var snapshot = Snapshot().Gcd(1.4f).Buff(A.TechnicalStepBuff.Id)
            .Buff(A.FourfoldFanDance.Id).Gauge(s =>
            {
                s.Gauges.Dancer.Dancing = true;
                s.Gauges.Dancer.CompletedSteps = 2;
                s.Gauges.Dancer.NextStep = A.Jete.Id;
            }).Build();
        var suggestion = Session().Resolve(mode, snapshot, new FakeActionState().Unusable(A.Jete.Id));
        Assert.Equal(mode == RotationMode.Aoe ? A.Windmill.Id : A.Cascade.Id, suggestion.Action.Id);
    }

    [Theory]
    [InlineData(62, true)]
    [InlineData(68, true)]
    [InlineData(70, false)]
    [InlineData(100, false)]
    public void DevilmentWaitsForTechnicalAtTheLevelsThatHaveIt(byte level, bool standalone)
    {
        var snapshot = Snapshot(level).Gcd(1.6f).Build();
        var actions = new FakeActionState().OnCooldown(A.Flourish.Id, 60);
        var before = Session().Resolve(RotationMode.SingleTarget, snapshot, actions);
        Assert.Equal(standalone, before.Action.Id == A.Devilment.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.TechnicalFinishBuff.Id, 20, 1)];
        Assert.Equal(A.Devilment.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }

    [Theory]
    [InlineData(60, false)]
    [InlineData(62, true)]
    [InlineData(100, true)]
    public void FeathersAreSpentInDevilmentAndAtCapButOtherwisePooled(byte level, bool pool)
    {
        var snapshot = Snapshot(level).Gcd(1.6f).Gauge(s => s.Gauges.Dancer.Feathers = 3).Build();
        var actions = Filler();
        Assert.Equal(!pool, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id == A.FanDance.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1), new(A.DevilmentBuff.Id, 15, 1)];
        Assert.Equal(A.FanDance.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        Assert.Equal(A.FanDanceII.Id, Session().Resolve(RotationMode.Aoe, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 50, 1)];
        snapshot.Gauges.Dancer.Feathers = 4;
        Assert.Equal(A.FanDance.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void ZeroGaugeBurstGetsTillanaThenDawnThenLastDanceWithoutOverwritingIt(RotationMode mode)
    {
        var snapshot = Snapshot().Buff(A.TechnicalFinishBuff.Id).Buff(A.DevilmentBuff.Id)
            .Buff(A.FlourishingFinish.Id, 30).Buff(A.DanceOfTheDawnReady.Id, 30)
            .Buff(A.LastDanceReady.Id, 20).Buff(A.FinishingMoveReady.Id, 30).Gauge(s =>
            {
                if (mode == RotationMode.Aoe)
                {
                    s.HasTarget = false;
                    s.TargetIsHostile = false;
                    s.InDowntime = true;
                }
            }).Build();
        var session = Session();
        Assert.Equal(A.Tillana.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
        snapshot.Gauges.Dancer.Esprit = 50;
        Assert.Equal(A.DanceOfTheDawn.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
        snapshot.Gauges.Dancer.Esprit = 0;
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.TechnicalFinishBuff.Id, 15, 1),
            new(A.LastDanceReady.Id, 15, 1), new(A.FinishingMoveReady.Id, 25, 1)];
        Assert.Equal(A.LastDance.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
        snapshot.SelfStatuses = snapshot.SelfStatuses.Where(s => s.Id != A.LastDanceReady.Id).ToArray();
        Assert.Equal(A.FinishingMove.Id, session.Resolve(mode, snapshot, Filler()).Action.Id);
    }

    [Theory]
    [InlineData(80, 16005u)]
    [InlineData(50, 16005u)]
    [InlineData(30, 25790u)]
    public void TillanaDoesNotWasteStoredEsprit(byte esprit, uint expected)
    {
        var snapshot = Snapshot().Buff(A.TechnicalFinishBuff.Id).Buff(A.FlourishingFinish.Id, 30)
            .Gauge(s => s.Gauges.Dancer.Esprit = esprit).Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.SingleTarget, snapshot, Filler()).Action.Id);
    }

    [Theory]
    [MemberData(nameof(LevelsAndModes))]
    public void SyncedFillerUsesProcsAndTheCorrectComboAndNeverUtility(byte level, RotationMode mode)
    {
        var aoe = mode == RotationMode.Aoe;
        var snapshot = Snapshot(level).Build();
        var session = Session();
        var actions = Filler();
        Assert.Equal(aoe ? A.Windmill.Id : A.Cascade.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        snapshot.LastComboAction = aoe ? A.Windmill.Id : A.Cascade.Id;
        snapshot.ComboTimeRemaining = 20;
        Assert.Equal(aoe ? A.Bladeshower.Id : A.Fountain.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.SilkenFlow.Id, 20, 1)];
        Assert.Equal(aoe ? A.Bloodshower.Id : A.Fountainfall.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.FlourishingSymmetry.Id, 20, 1)];
        Assert.Equal(aoe ? A.RisingWindmill.Id : A.ReverseCascade.Id, session.Resolve(mode, snapshot, actions).Action.Id);
        Assert.True(session.Resolve(mode, snapshot, actions).Action.Level <= level);
    }

    [Theory]
    [InlineData(91, 15989u)]
    [InlineData(92, 36983u)]
    public void LastDanceStartsAt92EvenIfAStaleProcIsPresent(byte level, uint expected)
    {
        var snapshot = Snapshot(level).Buff(A.LastDanceReady.Id).Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.SingleTarget, snapshot, Filler()).Action.Id);
    }

    [Fact]
    public void ExistingFanProcsAreSpentBeforeFlourishOrAnotherFeather()
    {
        var snapshot = Snapshot().Gcd(1.6f).Buff(A.FourfoldFanDance.Id)
            .Buff(A.ThreefoldFanDance.Id).Gauge(s => s.Gauges.Dancer.Feathers = 4).Build();
        var actions = Filler().OnCooldown(A.Flourish.Id, 0);
        Assert.Equal(A.FanDanceIV.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.ThreefoldFanDance.Id, 15, 1)];
        Assert.Equal(A.FanDanceIII.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1)];
        Assert.Equal(A.Flourish.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }

    [Fact]
    public void AoEUsesFiveYalmsAroundPlayerAndLevel100ActionsHaveRealUnlocks()
    {
        var job = JobRotationBase.Create<DancerRotation>();
        Assert.True(job.AoeCenteredOnPlayer);
        Assert.Equal(5f, job.AoeRadius);
        Assert.Equal(92, A.LastDance.Level);
        Assert.Equal(96, A.FinishingMove.Level);
        Assert.Equal(100, A.DanceOfTheDawn.Level);
    }

    [Theory]
    [InlineData(95, 15989u)]
    [InlineData(96, 36984u)]
    public void FinishingMoveStartsAt96(byte level, uint expected)
    {
        var snapshot = Snapshot(level).Buff(A.FinishingMoveReady.Id).Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.SingleTarget, snapshot, Filler()).Action.Id);
    }

    [Theory]
    [InlineData(99, 16005u)]
    [InlineData(100, 36985u)]
    public void DawnStartsAt100AndRequiresFiftyEsprit(byte level, uint expected)
    {
        var snapshot = Snapshot(level).Buff(A.DevilmentBuff.Id).Buff(A.DanceOfTheDawnReady.Id)
            .Gauge(s => s.Gauges.Dancer.Esprit = 50).Build();
        Assert.Equal(expected, Session().Resolve(RotationMode.SingleTarget, snapshot, Filler()).Action.Id);
        snapshot.Gauges.Dancer.Esprit = 40;
        Assert.Equal(A.Cascade.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, Filler()).Action.Id);
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void StarfallIsSpentBeforeItExpiresAndLastDanceCanCarryIntoTechnical(RotationMode mode)
    {
        var snapshot = Snapshot().Buff(A.LastDanceReady.Id, 20).Build();
        var actions = Filler().OnCooldown(A.TechnicalStep.Id, 5);
        Assert.NotEqual(A.LastDance.Id, Session().Resolve(mode, snapshot, actions).Action.Id);
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.FlourishingStarfall.Id, 2, 1)];
        actions.OnCooldown(A.TechnicalStep.Id, 0);
        Assert.Equal(A.StarfallDance.Id, Session().Resolve(mode, snapshot, actions).Action.Id);
    }

    [Fact]
    public void NativeDanceFormIdentifiesTechnicalWhenStatusPacketIsLate()
    {
        var snapshot = Snapshot().Gauge(s =>
        {
            s.Gauges.Dancer.Dancing = true;
            s.Gauges.Dancer.CompletedSteps = 2;
            s.Gauges.Dancer.NextStep = A.Entrechat.Id;
        }).Build();
        var actions = new FakeActionState().Resolving(A.TechnicalStep.Id, A.TechnicalFinish.Id);
        Assert.Equal(A.Entrechat.Id, Session().Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
    }

    [Fact]
    public void BurstCanDoubleWeaveAndGlobalsOnlyStillOverridesIt()
    {
        var session = Session();
        Assert.Equal(2, session.WeaveBudget);
        var snapshot = Snapshot().Gcd(1.9f).Buff(A.TechnicalFinishBuff.Id)
            .Buff(A.FlourishingFinish.Id).Build();
        var actions = Filler().OnCooldown(A.Devilment.Id, 0);
        Assert.Equal(A.Devilment.Id, session.Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        session.NotifyActionUsed(A.Devilment.Id);
        snapshot.GcdRemaining = 1.2f;
        snapshot.SelfStatuses = [new(A.StandardFinishBuff.Id, 40, 1), new(A.TechnicalFinishBuff.Id, 19, 1),
            new(A.ThreefoldFanDance.Id, 20, 1)];
        actions.OnCooldown(A.Devilment.Id, 120);
        Assert.Equal(A.FanDanceIII.Id, session.Resolve(RotationMode.SingleTarget, snapshot, actions).Action.Id);
        session.ApplySettings(new RotationSettings { UseOpener = false, SuggestionHoldSeconds = 0, WeaveStyle = WeaveStyle.None });
        Assert.Equal(0, session.WeaveBudget);
        Assert.Equal(ActionKind.Gcd, session.Resolve(RotationMode.SingleTarget, snapshot, actions).Kind);
    }
}
