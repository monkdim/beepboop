using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using Xunit.Abstractions;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Tests;

/// <summary>
/// Run the actual buttons against a simulated dummy. Model the cooldowns, gauge and
/// combo transitions that affect Meikyo, not damage, movement or network latency.
/// Each observation below is an action chosen by the engine, including the opener.
/// </summary>
public sealed class SamuraiBurstTimelineTests(ITestOutputHelper output)
{
    private const int Minutes = 15;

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
    public void EachMinuteGetsMeikyoAndTendoWithoutAccumulatingDrift(
        RotationMode mode, float gcd, WeaveStyle weave, float margin)
    {
        var fight = new DummyPull(100, mode, gcd, weave, margin);
        fight.Run();
        output.WriteLine("Meikyo (s) " + string.Join(", ", fight.Meikyo.Select(t => t.ToString("0.00"))));
        output.WriteLine("Tendo (s) " + string.Join(", ", fight.Tendo.Select(t => t.ToString("0.00"))));
        Assert.True(fight.ReachedFullCharges);
        Assert.Equal(fight.IkishotenUses, fight.OgiUses);
        Assert.Equal(fight.IkishotenUses, fight.ZanshinUses);
        var openerUses = mode == RotationMode.SingleTarget ? 2 : 1;
        Assert.Equal(openerUses, fight.Meikyo.Count(t => t < 20));
        Assert.Equal(openerUses + Minutes, fight.Meikyo.Count);
        Assert.Equal(openerUses + Minutes, fight.Tendo.Count);
        for (var i = 1; i <= Minutes; i++)
        {
            var start = i * 60;
            var meikyo = fight.Meikyo[openerUses + i - 1];
            var tendo = fight.Tendo[openerUses + i - 1];
            Assert.InRange(meikyo, start, start + (mode == RotationMode.SingleTarget ? 6f : 9f));
            Assert.InRange(tendo, meikyo, start + 20f);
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

    private sealed class DummyPull(byte level, RotationMode mode, float gcd, WeaveStyle weave, float margin = 0.15f)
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

            // Sample every GCD and the gaps between them. An Iaijutsu or Ogi cast
            // leaves room for only a late weave. Skip presses when nothing fits.
            for (var n = 0; n * gcd < Minutes * 60 + 20; n++)
            {
                var start = n * gcd;
                var hit = Press(start, 0)!;
                Assert.Equal(ActionKind.Gcd, hit.Kind);
                var cast = hit == A.OgiNamikiri || hit == A.Higanbana || hit == A.MidareSetsugekka
                    || hit == A.TenkaGoken || hit == A.TendoGoken || hit == A.TendoSetsugekka;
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
            actions.WithCharges(A.MeikyoShisui.Id, charges, capacity)
                .OnCooldown(A.Ikishoten.Id, Math.Max(0, ikishoten - at))
                .OnCooldown(A.HissatsuSenei.Id, Math.Max(0, spender - at))
                .OnCooldown(A.HissatsuGuren.Id, Math.Max(0, spender - at));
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
