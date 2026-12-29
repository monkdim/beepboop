using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using Xunit.Abstractions;

namespace OneTwoPunch.Core.Tests;

/// <summary>Exercise the real Sage buttons on a stationary dummy. Times are integer
/// milliseconds so a cooldown cannot finish early due to rounding over 15 minutes.</summary>
public sealed class SageBurstTimelineTests(ITestOutputHelper output)
{
    private const int Duration = 15 * 60_000;
    private const uint Eukrasia = 24290, Dosis = 24312, Dyskrasia = 24315, Toxikon = 24316,
        EukrasianDosis = 24314, EukrasianDyskrasia = 37032, Phlegma = 24313, Psyche = 37033, Lucid = 7562;

    [Theory]
    [InlineData(RotationMode.SingleTarget, EukrasianDosis, true)]
    [InlineData(RotationMode.SingleTarget, EukrasianDosis, false)]
    [InlineData(RotationMode.Aoe, EukrasianDyskrasia, true)]
    [InlineData(RotationMode.Aoe, EukrasianDyskrasia, false)]
    public void WithoutAdderstingPullWithAPreparedDotOrPrecastDosis(RotationMode mode, uint dot, bool prepared)
    {
        var pull = new DummyPull(mode, 2500, WeaveStyle.Single);
        pull.Run(addersting: 0, duration: 25_000, prepared: prepared);
        Assert.Empty(pull.Times(Toxikon));
        if (!prepared)
        {
            Assert.Contains(-1500, pull.Times(Dosis));
            Assert.Contains(1000, pull.Times(Eukrasia));
        }
        Assert.Contains(prepared ? 0 : 2000, pull.Times(dot));
        Assert.Equal(2, pull.Times(Phlegma).Length);
        Assert.InRange(Assert.Single(pull.Times(Psyche)), 5000, 24_999);
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget, 2400, WeaveStyle.Single)]
    [InlineData(RotationMode.SingleTarget, 2400, WeaveStyle.Double)]
    [InlineData(RotationMode.SingleTarget, 2500, WeaveStyle.Single)]
    [InlineData(RotationMode.SingleTarget, 2500, WeaveStyle.Double)]
    [InlineData(RotationMode.Aoe, 2400, WeaveStyle.Single)]
    [InlineData(RotationMode.Aoe, 2400, WeaveStyle.Double)]
    [InlineData(RotationMode.Aoe, 2500, WeaveStyle.Single)]
    [InlineData(RotationMode.Aoe, 2500, WeaveStyle.Double)]
    public void FifteenMinutesOfDelayedBuffs(RotationMode mode, int gcd, WeaveStyle weave)
    {
        var pull = new DummyPull(mode, gcd, weave);
        pull.Run();
        var phlegma = pull.Times(Phlegma);
        var psyche = pull.Times(Psyche);
        var dot = pull.Times(mode == RotationMode.Aoe ? EukrasianDyskrasia : EukrasianDosis);
        static string Seconds(IEnumerable<int> times) =>
            string.Join(", ", times.Select(t => (t / 1000d).ToString("0.00")));
        output.WriteLine($"{mode} {gcd / 1000d:F2} {weave} | Phlegma {Seconds(phlegma)}");
        output.WriteLine($"Psyche {Seconds(psyche)} | DoT {Seconds(dot)}");

        Assert.Contains(0, pull.Times(Toxikon));
        Assert.True(dot.Length >= 2, "Expected an opening DoT and a refresh.");
        Assert.Equal(gcd, dot[0]);
        Assert.NotEmpty(pull.Times(Lucid));
        Assert.Equal(15, psyche.Length);
        Assert.True(phlegma.Length >= 2, "Expected two opening Phlegmas.");
        Assert.True(phlegma[0] < psyche[0] && psyche[0] < phlegma[1], "Weave Psyche between the first two Phlegmas.");
        for (var minute = 0; minute < 15; minute++)
        {
            var start = minute * 60_000 + 5_000;
            var end = start + 20_000;
            Assert.InRange(psyche[minute], start, end - 1);
            if (minute % 2 != 0) continue;
            Assert.True(phlegma.Count(t => t >= start && t < end) == 2,
                $"Expected two Phlegmas in [{start / 1000}, {end / 1000}) seconds.");
            Assert.Contains(dot, t => t >= start && t < end);
            if (start + 120_000 <= Duration)
                Assert.Single(phlegma, t => t >= end && t < start + 120_000);
        }

        // Refresh the opener DoT under raid buffs before its natural expiry.
        Assert.InRange(dot[1], 20_000, 24_999);
        for (var i = 2; i < dot.Length; i++)
            Assert.InRange(dot[i] - dot[i - 1], 20_000, 30_000 + gcd);
        Assert.True(dot[^1] + 30_000 + gcd >= Duration);
    }

    private sealed class DummyPull(RotationMode mode, int gcd, WeaveStyle weave)
    {
        private readonly RotationSession session = new(JobRegistry.Create(40)!, new RotationSettings
        {
            UseOpener = true, SageControllerLayout = true, SageAoePneuma = false, WeaveStyle = weave,
        });
        private readonly CombatSnapshot s = new SnapshotBuilder().Job(40).Level(100)
            .Enemies(mode == RotationMode.Aoe ? 4 : 1).Gcd(0, gcd / 1000f).OutOfCombat().Build();
        private readonly FakeActionState actions = new();
        private readonly List<(uint Action, int At)> uses = [];
        private int charges = 2, refill = int.MaxValue, psycheReady, lucidReady, lucidUntil;
        private int dotUntil, nextTick = 3000;
        private uint dotStatus;

        public int[] Times(uint id) => uses.Where(u => u.Action == id).Select(u => u.At).ToArray();

        public void Run(byte addersting = 3, int duration = Duration, bool prepared = true)
        {
            s.TargetDistance = 4;
            s.TargetId = 42;
            s.Gauges.Sage.Addersting = addersting;
            if (addersting == 0) actions.Unusable(Toxikon);
            actions.Unusable(EukrasianDosis).Unusable(EukrasianDyskrasia);
            if (prepared && addersting > 0) Assert.Equal(Eukrasia, Press(-2000, 0));
            else if (prepared) PrepareEukrasia(); // Already toggled manually before the first press.
            for (var now = prepared ? 0 : -1500; now < duration;)
            {
                var spell = Press(now, 0);
                var recast = spell switch
                {
                    Eukrasia => 1000,
                    EukrasianDosis or EukrasianDyskrasia => 1500,
                    _ => gcd,
                };
                // Recheck every 50 ms during the gap. A cooldown can become available
                // after the first press, but every accepted weave consumes a full lock.
                var weaves = 0;
                for (var gap = spell == Dosis ? 1500 : 650; gap < recast && now + gap < duration;)
                {
                    if (Press(now + gap, recast - gap, recast) == 0)
                    {
                        gap += 50;
                        continue;
                    }
                    Assert.InRange(++weaves, 1, (int)weave);
                    Assert.True(recast - gap >= 750, "A weave violated the default 650 ms lock plus 100 ms margin.");
                    gap += 650;
                }
                now += recast;
            }
        }

        private void PrepareEukrasia()
        {
            Assert.False(s.Gauges.Sage.Eukrasia);
            s.Gauges.Sage.Eukrasia = true;
            actions.Unusable(Eukrasia).Usable(EukrasianDosis).Usable(EukrasianDyskrasia);
        }

        private uint Press(int at, int remaining, int total = 0)
        {
            while (at >= refill)
                refill = ++charges == 2 ? int.MaxValue : refill + 40_000;
            var full = charges == 2 ? 0 : refill - at + (1 - charges) * 40_000;
            actions.WithCharges(Phlegma, charges, 2, full / 1000f);
            if (charges == 0) actions.OnCooldown(Phlegma, (refill - at) / 1000f).Unusable(Phlegma);
            else actions.Usable(Phlegma);
            Cooldown(Psyche, psycheReady);
            Cooldown(Lucid, lucidReady);
            void Cooldown(uint id, int ready)
            {
                if (at < ready) actions.OnCooldown(id, (ready - at) / 1000f).Unusable(id);
                else actions.WithCharges(id, 1, 1, 0).Usable(id);
            }

            // Assume a high-Piety dummy loadout. Only Lucid restores extra MP,
            // with seven 550-MP ticks. No healing, movement or external buffs.
            while (at >= nextTick)
            {
                s.Mp = Math.Min(s.MaxMp, s.Mp + 320u + (nextTick <= lucidUntil ? 550u : 0u));
                nextTick += 3000;
            }
            s.Now = (at + 2000) / 1000d;
            s.CombatDuration = Math.Max(0, at) / 1000f;
            s.GcdRemaining = remaining / 1000f;
            s.GcdTotal = (total == 0 ? gcd : total) / 1000f;
            s.SelfStatuses = s.Gauges.Sage.Eukrasia ? [new(2606, float.PositiveInfinity, 1)] : [];
            s.TargetStatuses = at < dotUntil && dotStatus != 0 ? [new(dotStatus, (dotUntil - at) / 1000f, 1)] : [];

            var action = session.Resolve(mode, s, actions).Action;
            if (remaining > 0 && action.Kind == ActionKind.Gcd) return 0;
            Assert.Equal(remaining == 0 ? ActionKind.Gcd : ActionKind.OGcd, action.Kind);
            uses.Add((action.Id, at));
            session.NotifyActionUsed(action.Id);
            if (action.Kind == ActionKind.Gcd && action.Id is not (Toxikon or Eukrasia))
            {
                Assert.True(s.Mp >= 400, $"Out of MP at {at / 1000d:F2}s");
                s.Mp -= 400;
            }
            switch (action.Id)
            {
                case Eukrasia:
                    PrepareEukrasia();
                    break;
                case Toxikon:
                    Assert.True(s.Gauges.Sage.Addersting > 0);
                    if (--s.Gauges.Sage.Addersting == 0) actions.Unusable(Toxikon);
                    break;
                case EukrasianDosis or EukrasianDyskrasia:
                    Assert.True(s.Gauges.Sage.Eukrasia);
                    Assert.Equal(mode == RotationMode.Aoe ? EukrasianDyskrasia : EukrasianDosis, action.Id);
                    s.Gauges.Sage.Eukrasia = false;
                    actions.Usable(Eukrasia).Unusable(EukrasianDosis).Unusable(EukrasianDyskrasia);
                    dotStatus = action.Id == EukrasianDosis ? 2616u : 3897u;
                    dotUntil = at + 30_000;
                    break;
                case Phlegma:
                    Assert.True(charges > 0);
                    if (charges-- == 2) refill = at + 40_000;
                    break;
                case Psyche:
                    Assert.True(at >= psycheReady);
                    psycheReady = at + 60_000;
                    break;
                case Lucid:
                    Assert.True(at >= lucidReady);
                    lucidReady = at + 60_000;
                    lucidUntil = at + 21_000;
                    break;
                default:
                    Assert.False(s.Gauges.Sage.Eukrasia);
                    Assert.Equal(mode == RotationMode.Aoe && at >= 0 ? Dyskrasia : Dosis, action.Id);
                    break;
            }
            if (action.Id != Eukrasia) s.InCombat = true;
            return action.Id;
        }
    }
}
