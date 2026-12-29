using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Tests;

public sealed class SamuraiComboRecoveryTests
{
    private const ulong Ifrit = 0x40000001, Add = 0x40000002;
    private const float Gcd = 2.10f;

    // Keep the normal suggestion hold. A stale starter can still be accepted
    // by the game in the final half-second before the next weaponskill.
    private readonly RotationSession session = new(JobRegistry.Create(34)!,
        new RotationSettings { UseOpener = false });
    private readonly FakeActionState actions = new FakeActionState().Unusable(A.KaeshiNamikiri.Id);
    private readonly CombatSnapshot state = new SnapshotBuilder().Job(34).Level(50)
        .Gcd(0, Gcd).NoCombo().Gauge(s =>
        {
            s.TargetId = Ifrit;
            s.TargetDistance = 0;
        }).Build();

    private uint Next(double time, float remaining = 0)
    {
        state.Now = time;
        state.CombatDuration = (float)time;
        state.GcdRemaining = remaining;
        return session.Resolve(RotationMode.SingleTarget, state, actions).Action.Id;
    }

    private void UseStarter()
    {
        var starter = state.Level >= 92 ? A.Gyofu : A.Hakaze;
        Assert.Equal(starter.Id, Next(0));
        session.NotifyActionUsed(starter.Id);
    }

    [Fact]
    public void IfritTargetClearsInsideTheQueueWindowAndReturns()
    {
        session.ApplySettings(new RotationSettings { UseOpener = true, WeaveStyle = WeaveStyle.Double });
        state.SelfStatuses = [new(A.Fugetsu.Id, 24, 1), new(A.Fuka.Id, 18, 1)];
        state.TargetDistance = 0.17f;
        UseStarter();

        // The target disappeared 1.63s after Hakaze, while the next input
        // could queue. No nearby target should be selected on the ST button.
        state.HasTarget = state.TargetIsHostile = false;
        state.TargetId = CombatSnapshot.NoTarget;
        state.TargetDistance = float.PositiveInfinity;
        state.InDowntime = true;
        actions.Unusable(A.Jinpu.Id).Unusable(A.Shifu.Id).Unusable(A.Yukikaze.Id);
        Assert.Equal(A.Yukikaze.Id, Next(1.63, 0.47f));
        Assert.Equal(CombatSnapshot.NoTarget, state.TargetId);
        state.HasTarget = state.TargetIsHostile = true;
        state.TargetId = Ifrit;
        state.TargetDistance = 1.95f;
        state.InDowntime = false;
        actions.Usable(A.Jinpu.Id).Usable(A.Shifu.Id).Usable(A.Yukikaze.Id);
        Assert.Equal(A.Yukikaze.Id, Next(2.097));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(80)]
    [InlineData(92)]
    [InlineData(99)]
    public void LevelHundredOpenerCannotReserveSyncedActions(byte level)
    {
        session.ApplySettings(new RotationSettings { UseOpener = true, WeaveStyle = WeaveStyle.Double });
        state.Level = level;
        state.SelfStatuses = [new(A.Fugetsu.Id, 30, 1), new(A.Fuka.Id, 25, 1)];
        state.Gauges.Samurai.HasGetsu = true;
        Assert.Equal(A.Higanbana.Id, Next(1));
        Assert.False(session.OpenerActive);
        Assert.Equal(-1, session.OpenerStep);
        session.NotifyActionUsed(A.Higanbana.Id);
        state.Gauges.Samurai.HasGetsu = false;
        state.TargetStatuses = [new(A.HiganbanaBuff.Id, 59, 1)];
        Assert.Equal((level >= 92 ? A.Gyofu : A.Hakaze).Id, Next(3.10));
        Assert.False(session.OpenerActive);
    }

    [Fact]
    public void ConfirmedComboMemoryCoversOneGlobalOnlyAndClearsOnLevelSync()
    {
        UseStarter();
        Assert.Equal(A.Jinpu.Id, Next(2.10));
        Assert.Equal(A.Hakaze.Id, Next(3.50));
        session.NotifyActionUsed(A.Hakaze.Id);
        state.Level = 49;
        Assert.Equal(A.Hakaze.Id, Next(5.60));
    }

    [Theory]
    [InlineData(50, 1.65, false)]
    [InlineData(50, 2.097, true)]
    [InlineData(91, 1.65, true)]
    [InlineData(92, 2.097, false)]
    [InlineData(100, 1.65, true)]
    public void ConfirmedStarterSurvivesMissingComboDuringQueueAndAWeave(byte level, double time, bool swap)
    {
        state.Level = level;
        UseStarter();
        Next(0.7, 1.4f);
        session.NotifyActionUsed(A.TrueNorth.Id);
        if (swap) state.TargetId = Add;

        Assert.Equal(A.Jinpu.Id, Next(time, Gcd - (float)time));
        Assert.Equal(0u, state.LastComboAction);
        Assert.Equal(0f, state.ComboTimeRemaining);
    }

    [Theory]
    [InlineData(50, false)]
    [InlineData(50, true)]
    [InlineData(100, false)]
    [InlineData(100, true)]
    public void MissingComboAfterTheSecondStepStillGivesTheMatchingFinisher(byte level, bool flower)
    {
        state.Level = level;
        if (flower) state.SelfStatuses = [new(A.Fugetsu.Id, 30, 1)];
        UseStarter();
        var second = flower ? A.Shifu : A.Jinpu;
        var finisher = flower ? A.Kasha : A.Gekko;

        Assert.Equal(second.Id, Next(2.10));
        session.NotifyActionUsed(second.Id);
        Assert.Equal(finisher.Id, Next(3.75, 0.45f));
        Assert.Equal(finisher.Id, Next(4.20));
        session.NotifyActionUsed(finisher.Id);
        Assert.Equal((level >= 92 ? A.Gyofu : A.Hakaze).Id, Next(6.30));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(17)]
    [InlineData(18)]
    public void SyncedRecoveryOnlyOffersLearnedSteps(byte level)
    {
        state.Level = level;
        UseStarter();
        Assert.Equal((level < 4 ? A.Hakaze : A.Jinpu).Id, Next(2.10));
    }

    [Fact]
    public void RepeatedPreviewsNeitherStartNorAdvanceACombo()
    {
        Assert.Equal(A.Hakaze.Id, Next(0));
        Assert.Equal(A.Hakaze.Id, Next(1.65, 0.45f));
        Assert.Equal(A.Hakaze.Id, Next(2.10));
        session.NotifyActionUsed(A.Hakaze.Id);
        Assert.Equal(A.Jinpu.Id, Next(3.75, 0.45f));
        Assert.Equal(A.Jinpu.Id, Next(4.20));
        Assert.Equal(0u, state.LastComboAction);
        Assert.Equal(0f, state.ComboTimeRemaining);
    }

    [Fact]
    public void LiveComboTakesPrecedenceOverRememberedStarter()
    {
        UseStarter();
        state.LastComboAction = A.Shifu.Id;
        state.ComboTimeRemaining = 29;
        Assert.Equal(A.Kasha.Id, Next(2.10));
    }

    [Fact]
    public void DeathClearsConfirmedStarterEvenWhenCombatContinues()
    {
        UseStarter();
        state.PlayerHpFraction = 0;
        Next(1.0, 1.1f);
        state.PlayerHpFraction = 1;
        Assert.Equal(A.Hakaze.Id, Next(2.10));
    }

    [Fact]
    public void StaleStarterExpiresWithoutAnotherUse()
    {
        UseStarter();
        Assert.Equal(A.Hakaze.Id, Next(31));
    }

    [Fact]
    public void ResetClearsConfirmedStarter()
    {
        UseStarter();
        session.Reset();
        Assert.Equal(A.Hakaze.Id, Next(2.10));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(100)]
    public void BriefBranchRefusalCannotRestartOrHoldTheStarterWhenJinpuRecovers(byte level)
    {
        state.Level = level;
        state.LastComboAction = (level >= 92 ? A.Gyofu : A.Hakaze).Id;
        state.ComboTimeRemaining = 28;
        actions.Refused(A.Jinpu.Id, 582);
        Assert.Contains(Next(1.65, 0.45f), new[] { A.Jinpu.Id, A.Shifu.Id, A.Yukikaze.Id });
        actions.Usable(A.Jinpu.Id);
        Assert.Equal(A.Jinpu.Id, Next(1.70, 0.40f));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(50, false)]
    [InlineData(50, true)]
    [InlineData(100, true)]
    public void AllBranchesBlockedKeepsTheIntendedFollowUpInsteadOfAStarter(byte level, bool flower)
    {
        state.Level = level;
        state.LastComboAction = (level >= 92 ? A.Gyofu : A.Hakaze).Id;
        state.ComboTimeRemaining = 28;
        if (flower) state.SelfStatuses = [new(A.Fugetsu.Id, 30, 1)];
        actions.Unusable(A.Jinpu.Id).Unusable(A.Shifu.Id).Unusable(A.Yukikaze.Id);
        Assert.Equal((flower ? A.Shifu : A.Jinpu).Id, Next(1.65, 0.45f));
    }
}
