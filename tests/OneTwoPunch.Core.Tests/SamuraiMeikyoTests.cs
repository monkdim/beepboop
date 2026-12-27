using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Tests;

public sealed class SamuraiMeikyoTests
{
    private static RotationSession Session(WeaveStyle weave = WeaveStyle.Single, bool opener = false) =>
        new(JobRegistry.Create(34)!, new RotationSettings
        {
            UseOpener = opener,
            WeaveStyle = weave,
            SuggestionHoldSeconds = 0f,
        });

    private static SnapshotBuilder Pull(byte level = 100) =>
        new SnapshotBuilder().Job(34).Level(level).Enemies(4).Gcd(1.6f, 2.15f)
            .Buff(A.Fugetsu.Id, 30).Buff(A.Fuka.Id, 30).Debuff(A.HiganbanaBuff.Id, 40);

    private static FakeActionState Actions() =>
        new FakeActionState().OnCooldown(A.Ikishoten.Id, 60).Unusable(A.KaeshiNamikiri.Id);

    [Fact]
    public void ARunningTimerAfterAFinisherDoesNotBlockEitherButtonAtAnySyncedLevel()
    {
        for (byte level = 49; level <= 100; level++)
        {
            var actions = Actions().WithCharges(A.MeikyoShisui.Id, 1, level >= 76 ? 2 : 1);
            foreach (var finisher in new[] { A.Gekko, A.Kasha, A.Yukikaze, A.Mangetsu, A.Oka })
            {
                if (finisher.Level > level)
                    continue;

                var mode = finisher == A.Oka || finisher == A.Mangetsu
                    ? RotationMode.Aoe : RotationMode.SingleTarget;
                var snapshot = Pull(level).Combo(finisher.Id, 28f).Build();
                var result = Session().Resolve(mode, snapshot, actions);
                Assert.Equal(level >= 50, result.Action.Id == A.MeikyoShisui.Id);
            }
        }
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void EarlyRefillsWaitForTheOddAndEvenBurstAfterTheOpener(RotationMode mode)
    {
        var session = Session(WeaveStyle.Double, opener: true);
        foreach (var step in session.Job.Opener!.Steps)
            session.NotifyActionUsed(step.Id);
        Assert.False(session.OpenerActive);

        var actions = Actions();
        var finisher = mode == RotationMode.Aoe ? A.Oka : A.Yukikaze;
        // Charging starts at the first use, 14 seconds before the pull.
        foreach (var (refill, time) in new[] { (41, 60), (96, 120) })
        {
            var pull = Pull().Combo(finisher.Id).At(refill).Gauge(s =>
            {
                s.CombatDuration = refill;
                s.Gauges.Samurai.Kenki = 50;
            }).Build();
            session.NotifyActionUsed(finisher.Id);
            var spend = mode == RotationMode.Aoe ? A.HissatsuGuren : A.HissatsuSenei;
            actions.WithCharges(A.MeikyoShisui.Id, 1, 2).OnCooldown(spend.Id, time - refill);
            Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(mode, pull, actions).Action.Id);
            pull.Now = pull.CombatDuration = time - 0.1f;
            Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(mode, pull, actions).Action.Id);
            pull.Now = pull.CombatDuration = time;
            actions.OnCooldown(spend.Id, 0);
            Assert.Equal(A.MeikyoShisui.Id, session.Resolve(mode, pull, actions).Action.Id);
            session.NotifyActionUsed(A.MeikyoShisui.Id);
            var active = Pull().At(time + 0.7).Gcd(0.9f).Buff(A.MeikyoShisuiBuff.Id, 19, 3)
                .Gauge(s => { s.CombatDuration = time + 0.7f; s.Gauges.Samurai.Kenki = 50; }).Build();
            if (time == 120)
            {
                Assert.NotEqual(spend.Id, session.Resolve(mode, active, actions).Action.Id);
                session.NotifyActionUsed(finisher.Id);
                active.Now = active.CombatDuration = 125;
            }
            Assert.Equal(spend.Id, session.Resolve(mode, active, actions).Action.Id);
            session.NotifyActionUsed(spend.Id);
            actions.OnCooldown(spend.Id, 60);
            active.Gauges.Samurai.Kenki = 0;
            Assert.Equal(ActionKind.Gcd, session.Resolve(mode, active, actions).Kind);
        }
    }

    [Fact]
    public void BothButtonsShareOneUseEvenWithASecondChargeAndDelayedBuffs()
    {
        var session = Session(WeaveStyle.Double);
        session.ApplySettings(session.Settings with { SuggestionHoldSeconds = 0.15f });
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 2, 2);
        var pull = Pull().At(360).Gauge(s => s.CombatDuration = 360).Build();
        foreach (var mode in new[] { RotationMode.SingleTarget, RotationMode.Aoe, RotationMode.SingleTarget })
            Assert.Equal(A.MeikyoShisui.Id, session.Resolve(mode, pull, actions).Action.Id);

        session.NotifyActionUsed(A.MeikyoShisui.Id);
        actions.WithCharges(A.MeikyoShisui.Id, 1, 2);
        foreach (var time in new[] { 360.05f, 372f, 415f })
        {
            pull.Now = pull.CombatDuration = time;
            Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(RotationMode.Aoe, pull, actions).Action.Id);
            Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id);
        }
        pull.Now = pull.CombatDuration = 420;
        Assert.Equal(A.MeikyoShisui.Id, session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(75)]
    [InlineData(76)]
    [InlineData(100)]
    public void AChargeAtFiftyFiveWaitsForTheMinuteAndStillNeedsARealWeave(byte level)
    {
        var session = Session();
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 1, level < 76 ? 1 : 2);
        var pull = Pull(level).At(55).Gauge(s => s.CombatDuration = 55).Build();
        uint Next() => session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id;
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
        pull.Now = pull.CombatDuration = 60;
        pull.GcdRemaining = 0.25f;
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
        pull.GcdRemaining = 1.5f;
        actions.WithCharges(A.MeikyoShisui.Id, 0, level < 76 ? 1 : 2);
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
        actions.WithCharges(A.MeikyoShisui.Id, 1, level < 76 ? 1 : 2);
        Assert.Equal(A.MeikyoShisui.Id, Next());
    }

    [Fact]
    public void LateSingleChargeRecoversTowardTheOriginalSchedule()
    {
        var session = Session();
        var actions = Actions();
        var rechargeAt = 0f;
        void Check(float time, bool expected)
        {
            actions.WithCharges(A.MeikyoShisui.Id, time >= rechargeAt ? 1 : 0, 1);
            var pull = Pull(75).At(time).Gauge(s => s.CombatDuration = time).Build();
            session.NotifyActionUsed(A.Gekko.Id);
            var choice = session.Resolve(RotationMode.SingleTarget, pull, actions).Action;
            Assert.Equal(expected, choice.Id == A.MeikyoShisui.Id);
            if (expected)
            {
                session.NotifyActionUsed(choice.Id);
                rechargeAt = time + 55;
            }
        }

        Check(73, true);     // Missed the first 13 seconds of burst.
        Check(120, false);   // No spare charge at level 75.
        Check(128, true);
        Check(180, false);
        Check(183, true);
        Check(238, false);   // Available again, but too early.
        Check(240, true);
    }

    [Fact]
    public void DelayOrMissingAnEntireWindowDoesNotMoveLaterBursts()
    {
        var session = Session();
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 2, 2);
        uint Next(float time, bool downtime = false) => session.Resolve(RotationMode.SingleTarget,
            Pull().At(time).Downtime(downtime).Gauge(s => s.CombatDuration = time).Build(), actions).Action.Id;

        Assert.NotEqual(A.MeikyoShisui.Id, Next(60, downtime: true));
        Assert.Equal(A.MeikyoShisui.Id, Next(73));
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        session.NotifyActionUsed(A.Gekko.Id);
        Assert.Equal(A.MeikyoShisui.Id, Next(120));
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        session.NotifyActionUsed(A.Kasha.Id);
        Assert.NotEqual(A.MeikyoShisui.Id, Next(180, downtime: true));
        Assert.NotEqual(A.MeikyoShisui.Id, Next(212));
        Assert.Equal(A.MeikyoShisui.Id, Next(240));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ManualUseConsumesTheWindowUntilANewPull(bool reset)
    {
        var session = Session(WeaveStyle.Double);
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 2, 2);
        var pull = Pull().Combo(A.Jinpu.Id).Build();
        Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id);
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        pull.ComboTimeRemaining = 0;
        Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id);
        if (reset)
            session.Reset();
        else
            session.Resolve(RotationMode.SingleTarget, Pull().OutOfCombat().Build(), actions);
        Assert.Equal(A.MeikyoShisui.Id, session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id);
    }

    [Fact]
    public void SlowerLoopCanOnlySpendASpareIfTheNextMinuteIsCovered()
    {
        var session = Session();
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 1, 2);
        var primary = Pull().At(360).Gauge(s => s.CombatDuration = 360).Build();
        Assert.Equal(A.MeikyoShisui.Id, session.Resolve(RotationMode.SingleTarget, primary, actions).Action.Id);
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        session.NotifyActionUsed(A.Yukikaze.Id);
        var pull = Pull().Combo(A.Yukikaze.Id).Gcd(1.5f, 2.14f).At(386).Gauge(s =>
        {
            s.CombatDuration = 386;
            s.Gauges.Samurai.HasSetsu = true;
        }).Build();
        uint Next() => session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id;
        Assert.NotEqual(A.MeikyoShisui.Id, Next()); // No recharge information.
        actions.WithCharges(A.MeikyoShisui.Id, 1, 2, 53);
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
        actions.WithCharges(A.MeikyoShisui.Id, 1, 1, 0);
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
        actions.WithCharges(A.MeikyoShisui.Id, 1, 2, 40);
        pull.GcdTotal = 2.08f;
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
        pull.GcdTotal = 2.14f;
        Assert.Equal(A.MeikyoShisui.Id, Next());
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        session.NotifyActionUsed(A.Yukikaze.Id);
        Assert.NotEqual(A.MeikyoShisui.Id, Next());
    }

    [Fact]
    public void FinishTheComboBeforeOgiOnlyWhenItOpensAMeikyoWeave()
    {
        var actions = Actions();
        uint Next(float ogiRemaining, WeaveStyle weave = WeaveStyle.Single)
        {
            var pull = Pull().Gcd(0).Combo(A.Jinpu.Id).Buff(A.OgiNamikiriReady.Id, ogiRemaining).Build();
            return Session(weave).Resolve(RotationMode.SingleTarget, pull, actions).Action.Id;
        }

        Assert.Equal(A.Gekko.Id, Next(28));
        Assert.Equal(A.OgiNamikiri.Id, Next(4));
        Assert.Equal(A.OgiNamikiri.Id, Next(28, WeaveStyle.None));
        actions.Unusable(A.MeikyoShisui.Id);
        Assert.Equal(A.OgiNamikiri.Id, Next(28));
    }

    [Fact]
    public void WaitsOnlyForRealComboLinks()
    {
        foreach (var link in new[] { A.Hakaze, A.Gyofu, A.Jinpu, A.Shifu, A.Fuga, A.Fuko })
        {
            var mode = link == A.Fuga || link == A.Fuko ? RotationMode.Aoe : RotationMode.SingleTarget;
            var snapshot = Pull().Combo(link.Id).Build();
            Assert.NotEqual(A.MeikyoShisui.Id, Session().Resolve(mode, snapshot, Actions()).Action.Id);
            snapshot.ComboTimeRemaining = 0;
            Assert.Equal(A.MeikyoShisui.Id, Session().Resolve(mode, snapshot, Actions()).Action.Id);
        }
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void ProtectsRemainingStacksTendoAndWeaveLimits(RotationMode mode)
    {
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 2, 2);
        foreach (var snapshot in new[] {
            Pull().Buff(A.MeikyoShisuiBuff.Id, 8, 1).Build(),
            Pull().Buff(A.Tendo.Id, 10).Build(),
            Pull().Gcd(0.3f).Build(),
        })
            Assert.NotEqual(A.MeikyoShisui.Id, Session().Resolve(mode, snapshot, actions).Action.Id);

        Assert.NotEqual(A.MeikyoShisui.Id, Session(WeaveStyle.None).Resolve(mode, Pull().Build(), actions).Action.Id);
        actions.Unusable(A.MeikyoShisui.Id);
        Assert.NotEqual(A.MeikyoShisui.Id, Session().Resolve(mode, Pull().Build(), actions).Action.Id);
    }

    [Fact]
    public void UntargetedPackUsesMeikyoThenGoesStraightToTheMissingStamp()
    {
        var session = Session();
        var actions = Actions();
        var pack = Pull().Combo(A.Mangetsu.Id).Downtime().Gauge(s =>
        {
            s.HasTarget = s.TargetIsHostile = false;
            s.Gauges.Samurai.HasGetsu = true;
        });
        Assert.Equal(A.MeikyoShisui.Id, session.Resolve(RotationMode.Aoe, pack.Build(), actions).Action.Id);
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        var active = pack.Gcd(0).Buff(A.MeikyoShisuiBuff.Id, 18, 3).Build();
        Assert.Equal(A.Oka.Id, session.Resolve(RotationMode.Aoe, active, actions).Action.Id);
        active.Gauges.Samurai.HasKa = true;
        Assert.Equal(A.TendoGoken.Id, session.Resolve(RotationMode.Aoe, pack.Buff(A.Tendo.Id).Build(), actions).Action.Id);
    }

    [Fact]
    public void SingleTargetUsesDirectFinishersAroundHiganbanaThenSpendsTendo()
    {
        var session = Session();
        var actions = Actions();
        var pull = new SnapshotBuilder().Job(34).Buff(A.MeikyoShisuiBuff.Id, 18, 3)
            .Buff(A.Tendo.Id).Buff(A.Fugetsu.Id, 30).Buff(A.Fuka.Id, 30).Build();
        uint Next() => session.Resolve(RotationMode.SingleTarget, pull, actions).Action.Id;

        Assert.Equal(A.Gekko.Id, Next());
        pull.Gauges.Samurai.HasGetsu = true;
        Assert.Equal(A.Higanbana.Id, Next());
        pull = Pull().Gcd(0).Buff(A.MeikyoShisuiBuff.Id, 14, 2).Buff(A.Tendo.Id).Build();
        pull.SelfStatuses = [new(A.Fugetsu.Id, 38, 1), new(A.Fuka.Id, 26, 1),
            new(A.MeikyoShisuiBuff.Id, 14, 2), new(A.Tendo.Id, 24, 1)];
        Assert.Equal(A.Kasha.Id, Next());
        pull.Gauges.Samurai.HasKa = true;
        Assert.Equal(A.Gekko.Id, Next());
        pull.Gauges.Samurai.HasGetsu = true;
        pull.SelfStatuses = [new(A.Fugetsu.Id, 40, 1), new(A.Fuka.Id, 37, 1), new(A.Tendo.Id, 20, 1)];
        Assert.Equal(A.Gyofu.Id, Next());
        pull.LastComboAction = A.Gyofu.Id;
        pull.ComboTimeRemaining = 29;
        Assert.Equal(A.Yukikaze.Id, Next());
        pull.Gauges.Samurai.HasSetsu = true;
        Assert.Equal(A.TendoSetsugekka.Id, Next());
    }

    [Fact]
    public void RecorderShowsTheDifferenceBetweenReadyAndRefused()
    {
        var job = Session().Job;
        var snapshot = Pull().Combo(A.Kasha.Id).Build();
        var actions = Actions().WithCharges(A.MeikyoShisui.Id, 1, 2);
        Assert.Contains($"combo={A.Kasha.Id}:", job.DescribeGauge(snapshot));
        Assert.Contains("Meikyo Shisui=y1/2", job.DescribeReadiness(snapshot, actions));
        actions.Refused(A.MeikyoShisui.Id, 582);
        Assert.Contains("#582", job.DescribeReadiness(snapshot, actions));
    }
}
