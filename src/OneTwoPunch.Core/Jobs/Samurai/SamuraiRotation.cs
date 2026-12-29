using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Model;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Jobs.Samurai;

/// <summary>
/// Samurai, Dawntrail. Three combo branches feed three different Sen; three Sen spend into
/// an Iaijutsu. The branch choice is the whole job, and it is driven by which of the two
/// self-buffs is running out and which Sen is still missing.
/// <para>
/// The level 100 opener has its own Meikyo timings. Both regular priority lists
/// weave it between combos in each minute's burst.
/// </para>
/// </summary>
public sealed class SamuraiRotation : JobRotationBase
{
    public override uint JobId => 34;

    public override string Name => "Samurai";

    public override ActionRef SingleTargetButton => A.Hakaze;

    public override ActionRef AoeButton => A.Fuga;

    public override float AoeRadius => 5f;
    public override bool AoeCenteredOnPlayer => true;

    public override IReadOnlyList<ActionRef> AllActions => A.All;

    public override IReadOnlyList<StatusRef> AllStatuses => A.AllStatuses;

    public override ActionRef? PositionalRescue => A.TrueNorth;

    public override StatusRef? PositionalRescueStatus => A.TrueNorthBuff;

    public override ActionRef? BurstAction => A.Ikishoten;
    public override ActionRef? MinuteBurstAction => A.MeikyoShisui;

    public override string DescribeGauge(CombatSnapshot s) =>
        $"pull={s.CombatDuration:0.0}s sen={s.Gauges.Samurai.SenCount} kenki={s.Gauges.Samurai.Kenki} " +
        $"combo={s.LastComboAction}:{s.ComboTimeRemaining:0.0}s target={s.HasTarget}/{s.TargetIsHostile} " +
        $"edge={s.TargetDistance:0.00}y probe={s.TargetInRange} out={s.OutOfRangeFor:0.00}s";

    public override string DescribeReadiness(CombatSnapshot s, IActionState actions) =>
        Probe(actions, s.Level >= A.Gyofu.Level ? A.Gyofu : A.Hakaze)
        + (s.Level >= A.Jinpu.Level ? " " + Probe(actions, A.Jinpu) : "")
        + (s.Level >= A.Enpi.Level ? " " + Probe(actions, A.Enpi) : "")
        + (s.Level >= A.MeikyoShisui.Level ? " " + Probe(actions, A.MeikyoShisui) : "");

    /// <summary>
    /// The Balance's "Standard Opener" for Samurai level 100, Dawntrail patch 7.05. Meikyo
    /// Shisui goes up fourteen seconds before the pull so the three free finishers are
    /// Gekko, Kasha and Yukikaze - that is what makes Tendo Setsugekka the fourth global.
    /// </summary>
    private static readonly Opener Sequence = new(
        "The Balance standard", 100,
        A.MeikyoShisui,
        A.TrueNorth,
        A.Gekko,
        A.Kasha, A.Ikishoten,
        A.Yukikaze,
        A.TendoSetsugekka, A.HissatsuSenei,
        A.TendoKaeshiSetsugekka, A.MeikyoShisui,
        A.Gekko, A.Zanshin,
        A.Higanbana,
        A.OgiNamikiri, A.Shoha,
        A.KaeshiNamikiri,
        A.Kasha, A.HissatsuShinten,
        A.Gekko, A.HissatsuGyoten,
        A.Gyofu,
        A.Yukikaze, A.HissatsuShinten,
        A.TendoSetsugekka,
        A.TendoKaeshiSetsugekka)
    {
        // First weave window of the fight, on Gekko.
        PotionBeforeStep = 3,
        RecoverableWeaves = [A.HissatsuSenei, A.Zanshin, A.Shoha],
    };

    public override Opener? Opener => Sequence;

    protected override void Build()
    {
        BuildSingleTarget();
        BuildAoe();
    }

    private void BuildSingleTarget()
    {
        var p = SingleTarget;

        // Second Wind before anything else once you are hurt. It is a two minute cooldown
        // that spends most of a fight doing nothing, and noticing the moment to press it is
        // exactly the attention this plugin exists to not need - so it takes the first weave
        // slot going. That costs a little damage, which is the trade being made on purpose.
        p.OGcd(A.SecondWind).When(c => c.Hurt).Because("you are hurt");

        // And Bloodbath behind it. Second Wind is two minutes and a dungeon is much
        // longer than that, so the button used to have nothing left to offer once it
        // had gone - two recorded Monk runs have the player reaching past us for this
        // seventeen times between them. Second in order, so it is only ever the answer
        // when Second Wind is unavailable.
        p.OGcd(A.Bloodbath).When(c => c.Hurt).Because("you are hurt and Second Wind is down");

        // ---- Off-globals -------------------------------------------------
        // Ikishoten grants 50 Kenki, so throwing it at a full gauge wastes most of it.
        p.OGcd(A.Ikishoten)
            .When(c => !c.Downtime && c.Sam.Kenki <= 50)
            .Because("burst window");

        // Kenki spenders can weave mid-combo. Meikyo would have to wait for another finisher.
        AddMeikyo(p);
        p.OGcd(A.MeikyoShisui)
            .When(UseSpareMeikyo)
            .Because("catch up after the two-minute burst");

        AddKenkiBurst(p);

        p.OGcd(A.Shoha)
            .When(c => c.Sam.Meditation >= 3 && !SaveWeave(c))
            .Because("Meditation is full");

        // Kenki caps at 100 and Senei wants 25 held back for it.
        p.OGcd(A.HissatsuShinten)
            .When(CanSpendKenki)
            .Because("spend Kenki before it caps");

        // ---- GCDs --------------------------------------------------------
        // Iaijutsu follow-ups are free damage and expire, so they come first. Each is gated
        // by the game itself, so an unavailable one is skipped without needing a status.
        p.Gcd(A.TendoKaeshiSetsugekka).When(c => c.Buff(A.TendoKaeshiSetsugekkaBuff));
        p.Gcd(A.KaeshiSetsugekka).When(c => c.Buff(A.KaeshiSetsugekkaBuff));
        p.Gcd(A.KaeshiNamikiri);

        p.Gcd(A.OgiNamikiri)
            .When(UseOgi)
            .Because("Ogi Namikiri Ready");

        // Three Sen. Tendo upgrades it and is worth more, so it is checked first.
        p.Gcd(A.TendoSetsugekka)
            .When(c => c.Sam.SenCount == 3 && c.Buff(A.Tendo));

        p.Gcd(A.TenkaGoken).When(c => !c.Has(A.MidareSetsugekka) && c.Sam.SenCount == 2);
        p.Gcd(A.MidareSetsugekka)
            .When(c => c.Sam.SenCount == 3);

        // One Sen only goes into the dot, and only when the dot actually needs it.
        p.Gcd(A.Higanbana)
            .When(c => c.Sam.SenCount == 1
                       && c.DotExpiring(A.HiganbanaBuff, HiganbanaRefresh(c))
                       && HasBothBuffs(c)
                       && !c.Downtime)
            .Because("refresh Higanbana");

        p.Gcd(A.Enpi)
            .When(c => !InMelee(c) && !c.Snapshot.TargetIsDead && !c.Snapshot.InDowntime)
            .Because("out of range");

        p.Gcd(A.Gekko).When(c => PendingCombo(c) == A.Gekko).Needs(PositionalHint.Rear);
        p.Gcd(A.Kasha).When(c => PendingCombo(c) == A.Kasha).Needs(PositionalHint.Flank);
        p.Gcd(PendingCombo);

        // A refusal of one branch doesn't mean the combo has ended.
        p.Gcd(A.Jinpu).When(c => OnTheStarter(c) && !c.Buff(A.MeikyoShisuiBuff));
        p.Gcd(A.Shifu).When(c => OnTheStarter(c) && !c.Buff(A.MeikyoShisuiBuff));
        p.Gcd(A.Yukikaze).When(c => OnTheStarter(c) && !c.Sam.HasSetsu && !c.Buff(A.MeikyoShisuiBuff));
        p.Gcd(Starter).When(c => InMelee(c) && PendingCombo(c) is null);

        // Readiness can find an AoE fallback recipient. Only the AoE press hook uses
        // that recipient; keep ST damage dependent on the player's selected enemy.
        foreach (var rule in p.Rules.Skip(2))
            rule.When(c => c.HasTarget);
    }

    private void BuildAoe()
    {
        var p = Aoe;

        // Second Wind before anything else once you are hurt. It is a two minute cooldown
        // that spends most of a fight doing nothing, and noticing the moment to press it is
        // exactly the attention this plugin exists to not need - so it takes the first weave
        // slot going. That costs a little damage, which is the trade being made on purpose.
        p.OGcd(A.SecondWind).When(c => c.Hurt).Because("you are hurt");

        // And Bloodbath behind it. Second Wind is two minutes and a dungeon is much
        // longer than that, so the button used to have nothing left to offer once it
        // had gone - two recorded Monk runs have the player reaching past us for this
        // seventeen times between them. Second in order, so it is only ever the answer
        // when Second Wind is unavailable.
        p.OGcd(A.Bloodbath).When(c => c.Hurt).Because("you are hurt and Second Wind is down");

        p.OGcd(A.Ikishoten).When(c => (!c.Downtime || c.InCombat && c.Snapshot.EnemiesInAoeRange > 0) && c.Sam.Kenki <= 50).Because("burst window");

        AddMeikyo(p);

        AddKenkiBurst(p);

        p.OGcd(c => c.Has(A.HissatsuKyuten) ? A.HissatsuKyuten : A.HissatsuShinten)
            .When(CanSpendKenki)
            .Because("spend Kenki before it caps");

        p.OGcd(A.Shoha).When(c => c.Sam.Meditation >= 3 && !SaveWeave(c));
        p.Gcd(A.TendoKaeshiSetsugekka).When(c => c.Buff(A.TendoKaeshiSetsugekkaBuff));
        p.Gcd(A.KaeshiSetsugekka).When(c => c.Buff(A.KaeshiSetsugekkaBuff));
        p.Gcd(A.KaeshiNamikiri);
        p.Gcd(A.TendoKaeshiGoken).When(c => c.Buff(A.TendoKaeshiGokenBuff));
        p.Gcd(A.KaeshiGoken).When(c => c.Buff(A.KaeshiGokenBuff));
        p.Gcd(A.OgiNamikiri).When(UseOgi);

        p.Gcd(A.TendoSetsugekka).When(c => c.Sam.SenCount == 3 && c.Buff(A.Tendo));
        p.Gcd(A.MidareSetsugekka).When(c => c.Sam.SenCount == 3);
        p.Gcd(A.TendoGoken).When(c => c.Sam.SenCount == 2 && c.Buff(A.Tendo));
        p.Gcd(A.TenkaGoken).When(c => c.Sam.SenCount == 2);

        // Mangetsu and Oka refresh the same two buffs as the single-target branches.
        p.Gcd(A.Mangetsu)
            .When(c => (c.ComboIs(A.Fuko) || c.ComboIs(A.Fuga) || c.Buff(A.MeikyoShisuiBuff))
                       && (!c.Sam.HasGetsu || !c.Buff(A.MeikyoShisuiBuff) && NeedsFugetsu(c)));

        p.Gcd(A.Oka).When(c => c.ComboIs(A.Fuko) || c.ComboIs(A.Fuga) || c.Buff(A.MeikyoShisuiBuff));

        p.Gcd(A.Kasha).When(c => !c.Has(A.Oka) && c.Has(A.Kasha) && c.ComboIs(A.Shifu));
        p.Gcd(A.Shifu).When(c => !c.Has(A.Oka) && c.Has(A.Kasha) && c.Sam.HasGetsu && !c.Sam.HasKa && OnTheStarter(c));
        p.Gcd(c => Starter(c)).When(c => !c.Has(A.Oka) && c.Has(A.Kasha) && c.Sam.HasGetsu && !c.Sam.HasKa);
        p.Gcd(A.Jinpu).When(c => !c.Has(A.Fuga) && OnTheStarter(c) && ChooseBranch(c) == Branch.Moon);
        p.Gcd(A.Shifu).When(c => !c.Has(A.Fuga) && OnTheStarter(c) && ChooseBranch(c) == Branch.Flower);
        p.Gcd(c => c.Has(A.Fuko) ? A.Fuko : c.Has(A.Fuga) ? A.Fuga : Starter(c));
    }

    // Party buffs typically go up a few seconds after the pull. Keep setup
    // available immediately and anchor the damage to the same offset every 120s.
    private const float BuffDelay = 5f;
    private const float BuffEnd = BuffDelay + 20f;
    private static float UntilBuffs(RotationContext c) =>
        c.InCombat ? Math.Max(0, BuffDelay - c.CombatDuration % 120f) : 0;

    private static ActionRef KenkiBurst(RotationContext c) =>
        c.Mode == RotationMode.SingleTarget && c.Has(A.HissatsuSenei) ? A.HissatsuSenei : A.HissatsuGuren;

    private static void AddKenkiBurst(RotationPlan plan)
    {
        // Senei/Guren starts the next recast. Zanshin can use a later slot
        // and must leave 25 Kenki if that recast is about to finish.
        plan.OGcd(KenkiBurst)
            .When(c => (!c.Downtime || c.Mode == RotationMode.Aoe && c.InCombat && c.Snapshot.EnemiesInAoeRange > 0)
                       && c.Sam.Kenki >= 25 && UntilBuffs(c) <= 0)
            .Because("burst Kenki spend");
        plan.OGcd(A.Zanshin)
            .When(c => c.Buff(A.ZanshinReady) && c.Sam.Kenki >= 50
                       && (c.BuffTime(A.ZanshinReady) < UntilBuffs(c) + c.GcdTotal
                           || UntilBuffs(c) <= 0 && !SaveWeave(c)
                              && (c.Sam.Kenki >= 75 || !c.ReadyIn(KenkiBurst(c), 2 * c.GcdTotal))))
            .Because("Zanshin Ready");
    }

    private static bool CanSpendKenki(RotationContext c)
    {
        var reserve = c.Buff(A.ZanshinReady) ? 50 : 0;
        if (c.ReadyIn(KenkiBurst(c), 20f) || c.Mode == RotationMode.Aoe || c.ReadyIn(A.Ikishoten, 12f))
            reserve += 25;
        return c.Sam.Kenki >= 25 + reserve && !SaveWeave(c);
    }

    // Spending the next Meikyo stack can lock out a one-Sen refresh until
    // the next Iaijutsu, its follow-up and another combo have finished.
    private static float HiganbanaRefresh(RotationContext c) =>
        c.Has(A.TendoSetsugekka) && c.Buff(A.MeikyoShisuiBuff) && c.CombatDuration % 60f is >= BuffDelay and < 20
            ? 4 * c.GcdTotal + 0.5f : 5f;

    // If a recast ends partway through the last usable slot, don't spend
    // that slot on filler. Never wait past the safe weave cut-off.
    private static bool SaveWeave(RotationContext c)
    {
        var spend = KenkiBurst(c);
        if (!c.LastWeaveSlot || !c.Has(spend) || c.Sam.Kenki < 25)
            return false;
        var wait = Math.Max(c.Cd(spend), UntilBuffs(c));
        return wait > 0 && Math.Max(wait, c.Snapshot.AnimationLock) + c.Settings.AssumedAnimationLock
            + c.Settings.WeaveSafetyMargin <= c.GcdRemaining;
    }

    private static void AddMeikyo(RotationPlan plan) =>
        plan.OGcd(A.MeikyoShisui)
            .When(c => MeikyoDue(c) && !ComboInProgress(c))
            .Because("build Sen during the minute burst");

    // Only protect links that lead to another hit on the current button.
    private static bool ComboInProgress(RotationContext c) => c.Mode == RotationMode.Aoe
        ? c.ComboIs(A.Fuga) || c.ComboIs(A.Fuko)
        : OnTheStarter(c) || c.ComboIs(A.Jinpu) || c.ComboIs(A.Shifu);

    private static bool UseOgi(RotationContext c)
    {
        if (!c.Buff(A.OgiNamikiriReady) || !HasBothBuffs(c) || c.Moving)
            return false;

        // Make room for a one-Sen refresh before committing to two globals.
        // Leave room for Ogi, its follow-up and a spare global.
        if (c.Mode == RotationMode.SingleTarget && c.Has(A.TendoSetsugekka)
            && c.DotExpiring(A.HiganbanaBuff, 5 * c.GcdTotal)
            && c.CombatDuration % 120f + 3 * c.GcdTotal < BuffEnd
            && c.BuffTime(A.OgiNamikiriReady) > 4 * c.GcdTotal)
            return false;
        if (UntilBuffs(c) > c.GcdRemaining && c.BuffTime(A.OgiNamikiriReady) > UntilBuffs(c) + c.GcdTotal)
            return false;

        // Ogi and Kaeshi occupy two hits. Finish the combo that opens a Meikyo
        // weave first, unless Ogi is running out or we can't use the finishers.
        return c.BuffTime(A.OgiNamikiriReady) < 3 * c.GcdTotal
            || !ComboInProgress(c) || !MeikyoDue(c) || !c.Ready(A.MeikyoShisui);
    }

    // The 28-GCD minute falls behind the 29-GCD loop. After the main burst,
    // a spare Meikyo on the ice stamp can recover those globals. When there
    // is only one charge in hand, check the actual timer for the next charge.
    private static bool UseSpareMeikyo(RotationContext c)
    {
        var phase = c.CombatDuration % 120f;
        if (!c.InCombat || c.Downtime || !InMelee(c) || !c.Has(A.TendoSetsugekka)
            || c.GcdTotal <= 0 || MathF.Round(60f / c.GcdTotal) != 28
            || c.CombatDuration < 360f || phase is < 18f or >= 32f
            || c.LastMinuteBurstAt is not { } used || used < c.CombatDuration - phase || used % 120f >= 10f
            || c.MaxCharges(A.MeikyoShisui) < 2 || c.Charges(A.MeikyoShisui) < 1
            || c.Buff(A.MeikyoShisuiBuff) || c.Buff(A.Tendo) || ComboInProgress(c)
            || c.Sam.SenCount != 1 || !c.Sam.HasSetsu || c.DotExpiring(A.HiganbanaBuff, 10))
            return false;

        return c.Charges(A.MeikyoShisui) == 2
            || phase + c.Actions.TimeToFullCharges(A.MeikyoShisui.Id) <= 60f + 3 * c.GcdTotal;
    }

    private static bool MeikyoDue(RotationContext c)
    {
        // A charge refills in 55s, potentially starting before the pull. Always count
        // minutes from combat start so neither an early refill nor a missed weave
        // shifts the next burst. Save the charge if the whole window was lost.
        const float interval = 60f;
        const float window = 20f;
        var start = MathF.Floor(c.CombatDuration / interval) * interval;
        // Each missing Sen takes at least one more global. When the gauge
        // is already full, don't turn a pre-buff Midare into an early Tendo.
        var missing = Math.Max(0, (c.Mode == RotationMode.Aoe ? 2 : 3) - c.Sam.SenCount);
        if (c.Has(A.TendoSetsugekka) && c.GcdRemaining + missing * c.GcdTotal < UntilBuffs(c))
            return false;
        // Only use a real charge. At levels 50–75 a late cast can leave the sole
        // charge recharging when the next minute begins. Keep trying inside the window.
        return c.InCombat && c.MaxWeaves > 0 && c.CombatDuration - start < window
            && (c.LastMinuteBurstAt is null || c.LastMinuteBurstAt < start)
            && c.Charges(A.MeikyoShisui) > 0
            && !c.Buff(A.MeikyoShisuiBuff) && !c.Buff(A.Tendo)
            && (c.Mode == RotationMode.Aoe ? c.Snapshot.EnemiesInAoeRange > 0 : !c.Downtime && InMelee(c));
    }

    // The native check combines range and line of sight. A negative result
    // alone cannot justify Enpi when the target's hitbox is already in reach.
    public const float MeleeReach = 3f;
    private static bool InMelee(RotationContext c) => c.InRange || c.Snapshot.TargetDistance <= MeleeReach;

    internal static bool IsComboOrEnpi(ActionRef action) =>
        action == A.Enpi || action == A.Hakaze || action == A.Gyofu
        || action == A.Jinpu || action == A.Shifu || action == A.Yukikaze
        || action == A.Gekko || action == A.Kasha;

    internal static ActionRef? PendingCombo(RotationContext c)
    {
        if (c.Mode != RotationMode.SingleTarget && c.Has(A.Fuga))
            return null;
        if (c.Has(A.MeikyoShisui) && c.Buff(A.MeikyoShisuiBuff))
            return ChooseBranch(c) switch
            {
                Branch.Moon => A.Gekko,
                Branch.Flower => A.Kasha,
                _ => A.Yukikaze,
            };
        if (c.ComboIs(A.Jinpu) && c.Has(A.Gekko))
            return A.Gekko;
        if (c.ComboIs(A.Shifu) && c.Has(A.Kasha))
            return A.Kasha;
        if (!OnTheStarter(c) || !c.Has(A.Jinpu))
            return null;
        return ChooseBranch(c) switch
        {
            Branch.Ice => A.Yukikaze,
            Branch.Flower => A.Shifu,
            _ => A.Jinpu,
        };
    }

    /// <summary>
    /// The first step of the combo, in the form the player has. Hakaze becomes Gyofu at
    /// level 92 - a rename rather than a new button, the same way Fuga becomes Fuko.
    /// <para>
    /// Every rung here named Hakaze, including the unconditional one at the bottom of the
    /// list, and at level 92 that is an action the player no longer has. So the fallback
    /// could not match either, and a Samurai who finished a combo had nothing left in the
    /// whole list that could answer - reported as the button working for a few globals and
    /// then saying "nothing to suggest". Every other job in the plugin already spells this
    /// out; this one was the omission.
    /// </para>
    /// </summary>
    private static ActionRef Starter(RotationContext c) =>
        c.Has(A.Gyofu) ? A.Gyofu : A.Hakaze;

    /// <summary>
    /// Whether the combo is sitting on that first step. Asked of both forms because which
    /// one the game reports is the one that was actually cast.
    /// </summary>
    private static bool OnTheStarter(RotationContext c) =>
        c.ComboIs(A.Hakaze) || c.ComboIs(A.Gyofu);

    private enum Branch
    {
        /// <summary>Jinpu into Gekko. Refreshes Fugetsu, banks Getsu.</summary>
        Moon,

        /// <summary>Shifu into Kasha. Refreshes Fuka, banks Ka.</summary>
        Flower,

        /// <summary>Yukikaze. Banks Setsu, and is one GCD shorter.</summary>
        Ice,
    }

    /// <summary>
    /// Which combo branch to take out of Hakaze. Keeping the two self-buffs up beats banking
    /// a Sen, because losing Fugetsu costs damage on everything that follows.
    /// </summary>
    private static Branch ChooseBranch(RotationContext c)
    {
        // Each free Gekko or Kasha saves two attacks. Yukikaze saves only one.
        // Higanbana can spend a Sen between stacks, so recheck the gauge every time.
        if (c.Buff(A.MeikyoShisuiBuff))
        {
            if (!c.Sam.HasGetsu && (c.Sam.HasKa || c.BuffTime(A.Fugetsu) <= c.BuffTime(A.Fuka)))
                return Branch.Moon;
            if (!c.Sam.HasKa)
                return Branch.Flower;
            return Branch.Ice;
        }

        if (NeedsFugetsu(c))
            return Branch.Moon;

        if (NeedsFuka(c))
            return Branch.Flower;

        if (c.Has(A.Yukikaze) && !c.Sam.HasSetsu)
            return Branch.Ice;

        if (c.Has(A.Kasha) && !c.Sam.HasKa)
            return Branch.Flower;

        if (c.Has(A.Gekko) && !c.Sam.HasGetsu)
            return Branch.Moon;

        return c.Has(A.Yukikaze) ? Branch.Ice : c.Has(A.Shifu) ? Branch.Flower : Branch.Moon;
    }

    /// <summary>
    /// Both self-buffs up. Most of Samurai's big spends are only worth it under both, so
    /// this gates them rather than each rule re-deriving it.
    /// </summary>
    private static bool HasBothBuffs(RotationContext c) =>
        (!c.Has(A.Jinpu) || c.Buff(A.Fugetsu)) && (!c.Has(A.Shifu) || c.Buff(A.Fuka));

    /// <summary>True when Fugetsu will not survive another two globals.</summary>
    private static bool NeedsFugetsu(RotationContext c) =>
        c.Has(A.Jinpu) && c.BuffTime(A.Fugetsu) < c.GcdTotal * 2f;

    private static bool NeedsFuka(RotationContext c) =>
        c.Has(A.Shifu) && c.BuffTime(A.Fuka) < c.GcdTotal * 2f;
}
