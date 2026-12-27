using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using Xunit.Abstractions;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Tests;

/// <summary>
/// Run the actual buttons against a simulated dummy. Model the cooldowns, gauge and
/// combo transitions that affect burst timing, not damage, movement or network latency.
/// Each observation below is an action chosen by the engine, including the opener.
/// </summary>
public sealed class SamuraiBurstTimelineTests(ITestOutputHelper output)
{
    private const int Minutes = 15;

    [Fact]
    public void AShortNativeRefusalRetriesSeneiWithoutDisplacingMeikyoOrRepeatingIt()
    {
        var session = new RotationSession(JobRegistry.Create(34)!, new RotationSettings
        {
            UseOpener = true, WeaveStyle = WeaveStyle.Single, SuggestionHoldSeconds = 0,
        });
        foreach (var action in session.Job.Opener!.Steps.TakeWhile(a => a != A.HissatsuSenei))
            session.NotifyActionUsed(action.Id);
        var actions = new FakeActionState().Refused(A.HissatsuSenei.Id, 582);
        var pull = new SnapshotBuilder().Job(34).Level(100).Gcd(1f, 2.14f)
            .Gauge(s => { s.CombatDuration = 7; s.Gauges.Samurai.Kenki = 85; }).Build();
        ActionRef Next() => session.Resolve(RotationMode.SingleTarget, pull, actions).Action;
        Assert.Equal(A.TendoKaeshiSetsugekka, Next());
        session.NotifyActionUsed(A.TendoKaeshiSetsugekka.Id);
        actions.Usable(A.HissatsuSenei.Id);
        Assert.Equal(A.MeikyoShisui, Next());
        session.NotifyActionUsed(A.MeikyoShisui.Id);
        Assert.Equal(A.Gekko, Next());
        session.NotifyActionUsed(A.Gekko.Id);
        Assert.Equal(A.HissatsuSenei, Next());
        Assert.Equal(A.HissatsuSenei, Next());
        session.NotifyActionUsed(A.HissatsuSenei.Id);
        Assert.Equal(A.Higanbana, Next());
        session.NotifyActionUsed(A.Higanbana.Id);
        Assert.Equal(A.Zanshin, Next());
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget, 2.08f, WeaveStyle.Double, 0.15f)]
    [InlineData(RotationMode.SingleTarget, 2.08f, WeaveStyle.Single, 0.15f)]
    [InlineData(RotationMode.SingleTarget, 2.14f, WeaveStyle.Double, 0.15f)]
    [InlineData(RotationMode.SingleTarget, 2.14f, WeaveStyle.Single, 0.15f)]
    [InlineData(RotationMode.Aoe, 2.08f, WeaveStyle.Double, 0.15f)]
    [InlineData(RotationMode.Aoe, 2.08f, WeaveStyle.Single, 0.15f)]
    [InlineData(RotationMode.Aoe, 2.14f, WeaveStyle.Double, 0.15f)]
    [InlineData(RotationMode.Aoe, 2.14f, WeaveStyle.Single, 0.15f)]
    [InlineData(RotationMode.SingleTarget, 2.08f, WeaveStyle.Single, 0.10f)]
    [InlineData(RotationMode.SingleTarget, 2.08f, WeaveStyle.Double, 0.10f)]
    [InlineData(RotationMode.Aoe, 2.08f, WeaveStyle.Single, 0.10f)]
    [InlineData(RotationMode.Aoe, 2.08f, WeaveStyle.Double, 0.10f)]
    [InlineData(RotationMode.SingleTarget, 2.14f, WeaveStyle.Single, 0.10f)]
    [InlineData(RotationMode.SingleTarget, 2.14f, WeaveStyle.Double, 0.10f)]
    [InlineData(RotationMode.Aoe, 2.14f, WeaveStyle.Single, 0.10f)]
    [InlineData(RotationMode.Aoe, 2.14f, WeaveStyle.Double, 0.10f)]
    [InlineData(RotationMode.SingleTarget, 2.08f, WeaveStyle.Single, 0.15f, true)]
    [InlineData(RotationMode.SingleTarget, 2.08f, WeaveStyle.Double, 0.15f, true)]
    [InlineData(RotationMode.SingleTarget, 2.14f, WeaveStyle.Single, 0.15f, true)]
    [InlineData(RotationMode.SingleTarget, 2.14f, WeaveStyle.Double, 0.15f, true)]
    [InlineData(RotationMode.Aoe, 2.08f, WeaveStyle.Double, 0.15f, true)]
    [InlineData(RotationMode.Aoe, 2.14f, WeaveStyle.Double, 0.15f, true)]
    [InlineData(RotationMode.Aoe, 2.08f, WeaveStyle.Single, 0.15f, true)]
    [InlineData(RotationMode.Aoe, 2.14f, WeaveStyle.Single, 0.15f, true)]
    public void EachMinuteGetsMeikyoAndEveryTwoMinutesGetsTheFullDelayedBurst(
        RotationMode mode, float gcd, WeaveStyle weave, float margin, bool frequent = false)
    {
        var fight = new DummyPull(100, mode, gcd, weave, margin, frequent);
        fight.Run();
        var aoe = mode == RotationMode.Aoe;
        var spender = aoe ? A.HissatsuGuren : A.HissatsuSenei;
        var tendoHit = aoe ? A.TendoGoken : A.TendoSetsugekka;
        var burst = new List<ActionRef> { spender, tendoHit, aoe ? A.TendoKaeshiGoken : A.TendoKaeshiSetsugekka,
            A.OgiNamikiri, A.KaeshiNamikiri, A.Zanshin };
        if (!aoe) burst.AddRange([A.Higanbana, A.Shoha]);
        foreach (var skill in burst.Append(A.Ikishoten).Append(A.MeikyoShisui))
            output.WriteLine($"{mode} {gcd:F2} {weave} {margin:F2}{(frequent ? "F" : "")} {skill.Name} | " +
                string.Join(", ", fight.Times(skill).Select(t => t.ToString("0.00"))));
        // Check the opener and every even minute through 14:25. For casted hits
        // require both the start and the full 1.30s cast to be inside the buffs.
        for (var minute = 0; minute < Minutes; minute += 2)
        {
            var start = minute * 60 + 5;
            foreach (var skill in burst)
            {
                var cast = skill == tendoHit || skill == A.OgiNamikiri || skill == A.Higanbana ? 1.30f : 0f;
                Assert.True(fight.Times(skill).Any(t => t >= start && t + cast < start + 20),
                    $"Missing {skill.Name} in [{start}, {start + 20})");
            }
        }
        var spends = fight.Times(spender).Where(t => t < Minutes * 60).ToArray();
        Assert.Equal(Minutes, spends.Length);
        for (var i = 1; i < spends.Length; i++)
            Assert.True(spends[i] - spends[i - 1] >= 59.999f);
        Assert.Equal(8, fight.IkishotenUses);
        Assert.Equal(fight.IkishotenUses, fight.OgiUses);
        Assert.Equal(fight.IkishotenUses, fight.ZanshinUses);
        var openerUses = mode == RotationMode.SingleTarget ? 2 : 1;
        Assert.Equal(openerUses, fight.Meikyo.Count(t => t < 20));
        var spare = !aoe && gcd == 2.14f;
        if (spare)
            Assert.Single(fight.Meikyo.Where(t => t is >= 378f and < 392f));
        else
            Assert.True(fight.ReachedFullCharges);
        Assert.Equal(openerUses + Minutes + (spare ? 1 : 0), fight.Meikyo.Count);
        Assert.Equal(fight.Meikyo.Count, fight.Tendo.Count);
        for (var i = 1; i <= Minutes; i++)
        {
            var start = i * 60;
            // A delayed even burst can defer setup until after a pre-buff
            // Iaijutsu. The spare at six minutes can push the next refill to :06.
            var limit = i % 2 == 0 ? (aoe ? 11 : 8) : aoe || spare && i == 7 ? 9 : 6;
            var meikyo = Assert.Single(fight.Meikyo.Where(t => t >= start && t < start + 18));
            Assert.InRange(meikyo, start, start + limit);
            Assert.Contains(fight.Tendo, t => t >= meikyo && t < start + (i % 2 == 0 ? 25 : 20));
        }
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void SyncedBurstsRespectOneChargeUntil76AndNeverAssumeAPrepullUse(RotationMode mode)
    {
        for (byte level = 50; level < 100; level++)
        {
            var fight = new DummyPull(level, mode, 2.17f, WeaveStyle.Single);
            fight.Run();
            var times = fight.Meikyo;
            Assert.True(times.Count == Minutes + 1, $"Level {level}: {string.Join(", ", times)}");
            Assert.Empty(fight.Tendo);
            for (var i = 0; i <= Minutes; i++)
            {
                Assert.InRange(times[i], i * 60, i * 60 + 10f);
                if (level < 76 && i > 0)
                    Assert.True(times[i] - times[i - 1] >= 54.999f, $"Level {level} spent a second charge");
            }
            if (level is 50 or 75 or 76)
                output.WriteLine($"Level {level} (s) " + string.Join(", ", times.Select(t => t.ToString("0.00"))));
        }
    }

    private sealed class DummyPull(byte level, RotationMode mode, float gcd, WeaveStyle weave,
        float margin = 0.15f, bool frequent = false)
    {
        private readonly RotationSession session = new(JobRegistry.Create(34)!, new RotationSettings
        {
            UseOpener = mode == RotationMode.SingleTarget,
            WeaveStyle = weave,
            WeaveSafetyMargin = margin,
            SuggestPositionalRescue = false,
        });
        private readonly CombatSnapshot s = new SnapshotBuilder().Job(34).Level(level)
            .Enemies(mode == RotationMode.Aoe ? 5 : 1).Gcd(0, gcd).Build();
        private readonly FakeActionState actions = new FakeActionState().Unusable(A.KaeshiNamikiri.Id);
        private readonly Dictionary<uint, float> buffs = [];
        private readonly int capacity = level < 76 ? 1 : 2;
        private int charges = level < 76 ? 1 : 2;
        private int stacks;
        private float refill = float.PositiveInfinity;
        private float ikishoten = float.NegativeInfinity, spender = float.NegativeInfinity, dot;
        private readonly List<(ActionRef Action, float Time)> uses = [];
        public IEnumerable<float> Times(ActionRef a) => uses.Where(u => u.Action == a).Select(u => u.Time);
        public List<float> Meikyo { get; } = [];
        public List<float> Tendo { get; } = [];
        public int IkishotenUses { get; private set; }
        public int OgiUses { get; private set; }
        public int ZanshinUses { get; private set; }
        public bool ReachedFullCharges { get; private set; }

        public void Run()
        {
            if (level == 100 && mode == RotationMode.SingleTarget)
            {
                Assert.Equal(A.MeikyoShisui.Id, Press(-14, 0)!.Id);
                Assert.Equal(A.TrueNorth.Id, Press(-5, 0)!.Id);
            }

            // Run through the next minute's burst too, so a spare Meikyo near
            // the end of the fight cannot quietly take the 15:00 charge.
            for (var n = 0; n * gcd < Minutes * 60 + 20; n++)
            {
                var start = n * gcd;
                var hit = Press(start, 0)!;
                Assert.Equal(ActionKind.Gcd, hit.Kind);
                var cast = hit == A.OgiNamikiri || hit == A.Higanbana || hit == A.MidareSetsugekka
                    || hit == A.TenkaGoken || hit == A.TendoGoken || hit == A.TendoSetsugekka;
                if (frequent)
                {
                    // Scale the cast with skill speed and check every 50ms after
                    // it finishes. A weave imposes its own animation lock.
                    for (var gap = cast ? 1.30f * gcd / 2.5f : 0.64f; gap <= gcd - 0.65f - margin; )
                        gap += Press(start + gap, gcd - gap) is null ? 0.05f : 0.66f;
                    continue;
                }
                // Stress the original sparse inputs and a full 1.30s post-cast
                // delay. At 2.08 with the default margin this misses opener Senei.
                if (!cast)
                    Press(start + 0.64f, gcd - 0.64f);
                Press(start + 1.30f, gcd - 1.30f);
            }
        }

        private ActionRef? Press(float at, float remaining)
        {
            // Charges refill in series. Time spent at capacity buys no credit.
            while (at >= refill)
            {
                charges++;
                ReachedFullCharges |= charges == capacity;
                refill = charges == capacity ? float.PositiveInfinity : refill + 55;
            }
            var fullRecharge = charges == capacity ? 0 : refill - at + (capacity - charges - 1) * 55;
            actions.WithCharges(A.MeikyoShisui.Id, charges, capacity, fullRecharge)
                .OnCooldown(A.Ikishoten.Id, Math.Max(0, ikishoten - at))
                .OnCooldown(A.HissatsuSenei.Id, Math.Max(0, spender - at))
                .OnCooldown(A.HissatsuGuren.Id, Math.Max(0, spender - at));
            // FakeActionState normally accepts actions inside the GCD queue threshold.
            // Off-globals need the full recast and enough gauge before they can go off.
            void Available(ActionRef a, bool ready)
            {
                if (ready) actions.Usable(a.Id);
                else actions.Unusable(a.Id);
            }
            var sam = s.Gauges.Samurai;
            Available(A.Ikishoten, at >= ikishoten);
            Available(A.HissatsuSenei, at >= spender && sam.Kenki >= 25);
            Available(A.HissatsuGuren, at >= spender && sam.Kenki >= 25);
            Available(A.Zanshin, buffs.GetValueOrDefault(A.ZanshinReady.Id) > at && sam.Kenki >= 50);
            Available(A.Shoha, sam.Meditation >= 3);
            Available(A.HissatsuShinten, sam.Kenki >= 25);
            Available(A.HissatsuGyoten, sam.Kenki >= 10);
            s.Now = at + 14;
            s.InCombat = at >= 0;
            s.CombatDuration = Math.Max(0, at);
            s.GcdRemaining = remaining;
            s.SelfStatuses = buffs.Where(b => b.Value > at)
                .Select(b => new StatusEntry(b.Key, b.Value - at, (byte)(b.Key == A.MeikyoShisuiBuff.Id ? stacks : 1)))
                .ToArray();
            s.TargetStatuses = dot > at ? [new(A.HiganbanaBuff.Id, dot - at, 1)] : [];

            var action = session.Resolve(mode, s, actions).Action;
            if (remaining > 0 && action.Kind == ActionKind.Gcd)
                return null;
            uses.Add((action, at));
            session.NotifyActionUsed(action.Id);
            Apply(action, at);
            return action;
        }

        private void Apply(ActionRef a, float at)
        {
            ref var sam = ref s.Gauges.Samurai;
            int kenki = sam.Kenki;
            if (a == A.MeikyoShisui)
            {
                Assert.True(charges > 0);
                if (charges-- == capacity)
                    refill = at + 55;
                Meikyo.Add(at);
                stacks = 3;
                buffs[A.MeikyoShisuiBuff.Id] = at + 20;
                if (level == 100) buffs[A.Tendo.Id] = at + 30;
            }
            else if (a == A.Ikishoten)
            {
                IkishotenUses++;
                ikishoten = at + 120;
                if (level >= 90) buffs[A.OgiNamikiriReady.Id] = at + 30;
                if (level >= 96) buffs[A.ZanshinReady.Id] = at + 30;
                kenki += 50;
            }
            else if (a == A.Zanshin)
            {
                ZanshinUses++;
                buffs.Remove(A.ZanshinReady.Id);
                kenki -= 50;
            }
            else if (a == A.HissatsuSenei || a == A.HissatsuGuren)
            {
                spender = at + (level >= 94 ? 60 : 120);
                kenki -= 25;
            }
            else if (a == A.HissatsuShinten || a == A.HissatsuKyuten) kenki -= 25;
            else if (a == A.HissatsuGyoten) kenki -= 10;
            else if (a == A.Shoha) sam.Meditation = 0;
            else if (a == A.OgiNamikiri)
            {
                OgiUses++;
                buffs.Remove(A.OgiNamikiriReady.Id);
                actions.Usable(A.KaeshiNamikiri.Id);
                sam.Meditation++;
            }
            else if (a == A.KaeshiNamikiri) actions.Unusable(A.KaeshiNamikiri.Id);
            else if (a == A.KaeshiSetsugekka) buffs.Remove(A.KaeshiSetsugekkaBuff.Id);
            else if (a == A.KaeshiGoken) buffs.Remove(A.KaeshiGokenBuff.Id);
            else if (a == A.TendoKaeshiSetsugekka) buffs.Remove(A.TendoKaeshiSetsugekkaBuff.Id);
            else if (a == A.TendoKaeshiGoken) buffs.Remove(A.TendoKaeshiGokenBuff.Id);
            else if (a == A.MidareSetsugekka || a == A.TenkaGoken || a == A.Higanbana
                || a == A.TendoSetsugekka || a == A.TendoGoken)
            {
                if (a == A.TendoGoken || a == A.TendoSetsugekka)
                {
                    Assert.True(buffs.Remove(A.Tendo.Id));
                    Tendo.Add(at);
                    buffs[a == A.TendoGoken ? A.TendoKaeshiGokenBuff.Id : A.TendoKaeshiSetsugekkaBuff.Id] = at + 30;
                }
                else if (a == A.Higanbana) dot = at + 60;
                else buffs[a == A.MidareSetsugekka ? A.KaeshiSetsugekkaBuff.Id : A.KaeshiGokenBuff.Id] = at + 30;
                sam.HasKa = sam.HasGetsu = sam.HasSetsu = false;
                sam.Meditation++;
            }
            else if (a.Kind == ActionKind.Gcd)
            {
                s.LastComboAction = a.Id;
                s.ComboTimeRemaining = 30;
                if (a == A.Gekko || a == A.Mangetsu) sam.HasGetsu = true;
                if (a == A.Kasha || a == A.Oka) sam.HasKa = true;
                if (a == A.Yukikaze) sam.HasSetsu = true;
                if (a == A.Jinpu || a == A.Mangetsu || a == A.Gekko && stacks > 0) buffs[A.Fugetsu.Id] = at + 40;
                if (a == A.Shifu || a == A.Oka || a == A.Kasha && stacks > 0) buffs[A.Fuka.Id] = at + 40;
                if (stacks > 0 && --stacks == 0)
                    buffs.Remove(A.MeikyoShisuiBuff.Id);
                kenki += a == A.Yukikaze ? 15
                    : a == A.Gekko || a == A.Kasha || a == A.Mangetsu || a == A.Oka || a == A.Fuko ? 10
                    : 5;
            }
            sam.Kenki = level < 52 ? (byte)0 : (byte)Math.Clamp(kenki, 0, 100);
            sam.Meditation = Math.Min((byte)3, sam.Meditation);
        }
    }
}
