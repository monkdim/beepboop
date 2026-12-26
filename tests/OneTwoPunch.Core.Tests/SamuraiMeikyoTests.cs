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
    public void RechargedMeikyoReturnsAfterTheOpenerAndAgainAtTheNextBurst(RotationMode mode)
    {
        var session = Session(WeaveStyle.Double, opener: true);
        foreach (var step in session.Job.Opener!.Steps)
            session.NotifyActionUsed(step.Id);
        Assert.False(session.OpenerActive);

        var actions = Actions();
        var finisher = mode == RotationMode.Aoe ? A.Oka : A.Yukikaze;
        foreach (var time in new[] { 55, 110 })
        {
            var pull = Pull().Combo(finisher.Id).At(time - 1).Gauge(s =>
            {
                s.CombatDuration = time - 1;
                s.Gauges.Samurai.Kenki = 50;
            }).Build();
            session.NotifyActionUsed(finisher.Id);
            var spend = mode == RotationMode.Aoe ? A.HissatsuGuren : A.HissatsuSenei;
            actions.WithCharges(A.MeikyoShisui.Id, 0, 2).OnCooldown(spend.Id, 1);
            Assert.NotEqual(A.MeikyoShisui.Id, session.Resolve(mode, pull, actions).Action.Id);
            pull.Now = pull.CombatDuration = time;
            actions.WithCharges(A.MeikyoShisui.Id, 1, 2).OnCooldown(spend.Id, 0);
            Assert.Equal(A.MeikyoShisui.Id, session.Resolve(mode, pull, actions).Action.Id);
            session.NotifyActionUsed(A.MeikyoShisui.Id);
            var active = Pull().At(time + 0.7).Gcd(0.9f).Buff(A.MeikyoShisuiBuff.Id, 19, 3)
                .Gauge(s => s.Gauges.Samurai.Kenki = 50).Build();
            Assert.Equal(spend.Id, session.Resolve(mode, active, actions).Action.Id);
            session.NotifyActionUsed(spend.Id);
            Assert.Equal(ActionKind.Gcd, session.Resolve(mode, active, actions).Kind);
        }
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
