using System.Numerics;
using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Model;

namespace OneTwoPunch.Core.Jobs.Healers;

public sealed class SageRotation : JobRotationBase
{
    private static readonly ActionRef[] Actions =
    [
        new(24283, "Dosis", ActionKind.Gcd, 1),
        new(24306, "Dosis II", ActionKind.Gcd, 72),
        new(24312, "Dosis III", ActionKind.Gcd, 82),
        new(24297, "Dyskrasia", ActionKind.Gcd, 46),
        new(24315, "Dyskrasia II", ActionKind.Gcd, 82),
        new(24293, "Eukrasian Dosis", ActionKind.Gcd, 30),
        new(24308, "Eukrasian Dosis II", ActionKind.Gcd, 72),
        new(24314, "Eukrasian Dosis III", ActionKind.Gcd, 82),
        new(24290, "Eukrasia", ActionKind.Gcd, 30),
        new(24289, "Phlegma", ActionKind.Gcd, 26),
        new(24307, "Phlegma II", ActionKind.Gcd, 72),
        new(24313, "Phlegma III", ActionKind.Gcd, 82),
        new(37032, "Eukrasian Dyskrasia", ActionKind.Gcd, 82),
        new(37033, "Psyche", ActionKind.OGcd, 92),
        new(7562, "Lucid Dreaming", ActionKind.OGcd, 14),
        new(24304, "Toxikon", ActionKind.Gcd, 66),
        new(24316, "Toxikon II", ActionKind.Gcd, 82),
        new(24284, "Diagnosis", ActionKind.Gcd, 2),
        new(24285, "Kardia", ActionKind.OGcd, 4),
        new(24286, "Prognosis", ActionKind.Gcd, 10),
        new(24287, "Egeiro", ActionKind.Gcd, 12),
        new(7561, "Swiftcast", ActionKind.OGcd, 18),
        new(24291, "Eukrasian Diagnosis", ActionKind.Gcd, 30),
        new(24292, "Eukrasian Prognosis", ActionKind.Gcd, 30),
        new(37034, "Eukrasian Prognosis II", ActionKind.Gcd, 96),
        new(24288, "Physis", ActionKind.OGcd, 20),
        new(24302, "Physis II", ActionKind.OGcd, 60),
        new(24294, "Soteria", ActionKind.OGcd, 35),
        new(24296, "Druochole", ActionKind.OGcd, 45),
        new(24299, "Ixochole", ActionKind.OGcd, 52),
        new(24300, "Zoe", ActionKind.OGcd, 56),
        new(24309, "Rhizomata", ActionKind.OGcd, 74),
        new(24318, "Pneuma", ActionKind.Gcd, 90)
    ];
    private static readonly StatusRef[] Statuses =
    [
        new(2614, "Eukrasian Dosis"), new(2615, "Eukrasian Dosis II"), new(2616, "Eukrasian Dosis III"),
        new(2606, "Eukrasia"), new(3897, "Eukrasian Dyskrasia"), new(2605, "Kardion"), new(2610, "Soteria"),
        new(2604, "Kardia"), new(2611, "Zoe"), new(167, "Swiftcast")
    ];
    private static readonly Dictionary<uint, ActionRef> ById = Actions.ToDictionary(a => a.Id);
    private static readonly Dictionary<uint, StatusRef> StatusById = Statuses.ToDictionary(s => s.Id);
    private static ActionRef A(uint id) => ById[id];
    public static uint ActionId(uint seed) => A(seed).Id;
    private static StatusRef S(uint id) => StatusById[id];
    private static ActionRef Highest(RotationContext c, ActionRef[] actions)
    {
        for (var i = actions.Length - 1; i > 0; i--)
            if (c.Has(actions[i]))
                return actions[i];
        return actions[0];
    }

    public override uint JobId => 40;
    public override string Name => "Sage";
    public override float AoeRadius => 5;
    public override bool AoeCenteredOnPlayer => true;
    public override bool AlwaysUseSingleTargetBelowAoeMinimum => true;
    public override ActionRef SingleTargetButton => A(24283);
    public override ActionRef AoeButton => A(24297);
    public override IReadOnlyList<ActionRef> AllActions => Actions;
    public override IReadOnlyList<StatusRef> AllStatuses => Statuses;

    public override ActionRef? BurstAction => A(37033);

    public override string DescribeGauge(CombatSnapshot s) =>
        $"gall={s.Gauges.Sage.Addersgall} sting={s.Gauges.Sage.Addersting} eukrasia={s.Gauges.Sage.Eukrasia}";

    protected override void Build()
    {
        BuildRotation(SingleTarget, false);
        BuildRotation(Aoe, true);
        BuildHealingButtons();
    }

    // These are different views of the same toggle. The native form can
    // change before the status packet reaches the player.
    public static bool IsShield(uint id) => id == A(24291).Id || id == A(24292).Id || id == A(37034).Id;

    private static bool Prepared(RotationContext c) => c.Has(A(24290))
        && (c.Snapshot.Gauges.Sage.Eukrasia || c.Buff(S(2606)) || IsShield(c.CurrentFormOf(A(24284)))
            || IsShield(c.CurrentFormOf(A(24286))));

    // Estimate the party's 20-second buff window from pull time. Plan queued
    // spells for landing after the current recast, not the earlier button press.
    private const float Cycle = 120, BuffStart = 5, BuffEnd = 25;
    private static float SpellPhase(RotationContext c) => (c.CombatDuration + c.GcdRemaining) % Cycle;

    private static bool SpendPhlegma(RotationContext c, ActionRef spell)
    {
        if (!c.InCombat || !c.Has(A(24313)) || c.MaxCharges(spell) < 2)
            return true;

        var phase = SpellPhase(c);
        if (phase < BuffStart)
            return false;
        if (phase < BuffEnd)
            return true;

        // One spare charge between bursts. A second charge takes another
        // 40s after the next one to refill. Keep both for the next window
        // once spending one now would leave too little time to rebuild.
        var full = c.Actions.TimeToFullCharges(spell.Id);
        if (!float.IsFinite(full))
            return phase < 80;
        return phase + Math.Max(0, full - c.GcdRemaining) + 40 + c.GcdTotal < Cycle + BuffEnd;
    }

    private static bool RefreshDot(RotationContext c, bool area)
    {
        var single = c.Level >= 82 ? S(2616) : c.Level >= 72 ? S(2615) : S(2614);
        var remaining = c.DebuffTime(area ? S(3897) : single) - c.GcdRemaining;
        if (c.DebuffTime(area ? single : S(3897)) - c.GcdRemaining >= 3)
            return false;
        if (remaining < 3)
            return true;

        // Eukrasia precedes the actual DoT by a second. Refresh an older
        // application on the last safe global before estimated buffs end.
        return c.InCombat && c.Level >= 82 && SpellPhase(c) is >= 21 and < (BuffEnd - 1)
            && remaining <= 11;
    }

    private static bool EnemyInReach(RotationContext c) =>
        c.HasTarget && !c.Snapshot.TargetIsDead && !c.Snapshot.InDowntime && c.Snapshot.TargetDistance <= 25;

    // Player-relative positions in the horizontal plane. Pneuma is 25 yalms
    // long and four wide. A nearby enemy behind the caster is not in the beam.
    public static bool InPneumaLine(Vector2 aim, Vector2 enemy, float hitbox)
    {
        if (aim.LengthSquared() < 0.001f)
            return false;

        var direction = Vector2.Normalize(aim);
        var along = Vector2.Dot(direction, enemy);
        if (along <= 0)
            return false;

        var across = Math.Abs(direction.X * enemy.Y - direction.Y * enemy.X);
        var dx = Math.Max(0, along - 25);
        var dy = Math.Max(0, across - 2);
        return dx * dx + dy * dy <= hitbox * hitbox;
    }

    private void BuildRotation(RotationPlan p, bool aoe)
    {
        ActionRef[] singleFiller = [A(24283), A(24306), A(24312)];
        ActionRef[] areaFiller = [A(24297), A(24315)];
        ActionRef[] singleDot = [A(24293), A(24308), A(24314)];
        ActionRef[] phlegma = [A(24289), A(24307), A(24313)];
        p.OGcd(A(37033)).When(c => c.InCombat && c.HasTarget && !c.Downtime && !Prepared(c)
            && c.CombatDuration % Cycle >= BuffStart
            && !(c.CombatDuration < 9 && c.Snapshot.TargetDistance <= 6
                && c.Charges(A(24313)) >= 2 && c.Ready(A(24313))));
        p.OGcd(A(7562)).When(c => c.InCombat && c.Mp < 7000 && !Prepared(c));

        bool AreaDot(RotationContext c) => aoe && c.Has(A(37032)) && c.Snapshot.EnemiesInAoeRange > 0
            && (!c.HasTarget || c.Snapshot.TargetDistance <= AoeRadius);
        // Toxikon leaves a pre-pull Eukrasia intact for the opening DoT.
        // With no stock, pull with a normal cast instead of waiting on it.
        bool Prepull(RotationContext c) => !c.InCombat && c.Settings.UseOpener
            && c.Has(A(24316)) && EnemyInReach(c) && (!aoe || AreaDot(c));
        p.Gcd(A(24316)).When(c => Prepull(c) && Prepared(c) && c.Snapshot.Gauges.Sage.Addersting > 0);
        p.Gcd(c => Highest(c, singleFiller)).When(c => Prepull(c) && !Prepared(c)
            && c.Snapshot.Gauges.Sage.Addersting == 0 && !c.Moving);
        // The two DoTs overwrite one another. Only start Eukrasia when a
        // selected enemy gives us a real timer to check.
        p.Gcd(A(24290)).When(c => c.HasTarget && !c.Downtime && !Prepared(c)
            && RefreshDot(c, AreaDot(c)) && (!aoe || !c.Has(A(24297)) || AreaDot(c)));
        p.Gcd(c => AreaDot(c) ? A(37032) : Highest(c, singleDot))
            .When(c => Prepared(c) && (c.HasTarget || AreaDot(c)));
        p.Gcd(c => Highest(c, phlegma))
            .When(c => c.HasTarget && c.Snapshot.TargetDistance <= 6 && !Prepared(c)
                && SpendPhlegma(c, Highest(c, phlegma)));
        if (aoe)
            p.Gcd(A(24318)).When(c => c.Settings.SageAoePneuma && c.InCombat && EnemyInReach(c)
                && c.Snapshot.EnemiesInAoeRange >= AoeMinimumEnemies && c.Snapshot.TargetDistance <= AoeRadius
                && c.Snapshot.PneumaHitsAnotherEnemy && c.Mp >= 700 && !Prepared(c)
                && !c.Buff(S(2611)) && !c.Moving);
        p.Gcd(c => c.Has(A(24316)) ? A(24316) : A(24304))
            .When(c => c.HasTarget && !Prepared(c) && c.Snapshot.Gauges.Sage.Addersting > 0
                && (aoe ? c.Snapshot.TargetDistance <= AoeRadius : c.Moving));
        if (aoe)
            p.Gcd(c => Highest(c, areaFiller)).When(c => c.Snapshot.EnemiesInAoeRange > 0 && !Prepared(c));
        p.Gcd(c => Highest(c, singleFiller)).When(c => !Prepared(c));
    }

    private void BuildHealingButtons()
    {
        static bool NeedsGall(RotationContext c, ActionRef heal) => c.Settings.SageControllerLayout
            && c.Snapshot.Gauges.Sage.Addersgall == 0 && c.Has(heal) && c.Cd(heal) <= c.Settings.GcdReadyThreshold;
        static bool Ally(RotationContext c) => c.Snapshot.HasTarget && !c.Snapshot.TargetIsHostile
            && !c.Snapshot.InDowntime && c.Snapshot.TargetDistance <= 30;
        static bool Kardion(RotationContext c) => c.Snapshot.HasTarget && !c.Snapshot.TargetIsHostile
            && !c.Snapshot.TargetIsDead && c.Debuff(S(2605));

        var single = AddHealingButton(A(24296), "Single-target burst heal",
            "Druochole, then Diagnosis without Eukrasia. Controller mode can refill with Rhizomata first.");
        single.OGcd(A(24296)).When(c => c.Snapshot.Gauges.Sage.Addersgall > 0);
        single.OGcd(A(24309)).When(c => NeedsGall(c, A(24296))
            && (!c.Snapshot.HasTarget || c.HasTarget || Ally(c) && !c.Snapshot.TargetIsDead));
        single.Gcd(A(24284)).When(c => !Prepared(c));

        var sustain = AddHealingButton(A(24294), "Single-target sustain",
            "Soteria on your selected Kardia partner. Controller mode can assign Kardia once, then boost it from any target.");
        sustain.OGcd(A(24285)).When(c => c.Settings.SageControllerLayout && Ally(c) && !c.Snapshot.TargetIsDead
            && !c.Buff(S(2604)) && !Kardion(c));
        sustain.OGcd(A(24294)).When(c => !c.Buff(S(2610))
            && (Kardion(c) || c.Settings.SageControllerLayout && c.Buff(S(2604))));

        var group = AddHealingButton(A(24299), "Group burst heal",
            "Ixochole, then Prognosis without Eukrasia. Controller mode can refill with Rhizomata first.");
        group.OGcd(A(24299)).When(c => c.Snapshot.Gauges.Sage.Addersgall > 0);
        group.OGcd(A(24309)).When(c => NeedsGall(c, A(24299)));
        group.Gcd(A(24286)).When(c => !Prepared(c));

        var regen = AddHealingButton(A(24288), "Group regen",
            "Physis II or Physis. Waits on cooldown and never spends a shield or mitigation.");
        regen.OGcd(c => c.Has(A(24302)) ? A(24302) : A(24288));

        var shield = AddHealingButton(A(24284), "Single-target shield",
            "Eukrasia, then Eukrasian Diagnosis. Each step takes a press.");
        static bool ShieldTarget(RotationContext c) => !c.Snapshot.HasTarget || c.HasTarget
            || Ally(c) && !c.Snapshot.TargetIsDead;
        shield.Gcd(A(24290)).When(c => c.Mp >= 800 && ShieldTarget(c) && !Prepared(c));
        shield.Gcd(A(24291)).When(c => c.Mp >= 800 && ShieldTarget(c) && Prepared(c));

        var shields = AddHealingButton(A(24286), "Group shield",
            "Eukrasia, then Eukrasian Prognosis or its level 96 upgrade.");
        shields.Gcd(A(24290)).When(c => c.Mp >= 800 && !Prepared(c));
        shields.Gcd(c => c.Has(A(37034)) ? A(37034) : A(24292)).When(c => c.Mp >= 800 && Prepared(c));

        var beam = AddHealingButton(A(24318), "Zoe and Pneuma",
            "Select an enemy. Use Zoe if ready, then press again for Pneuma.");
        static bool CanBeam(RotationContext c) => EnemyInReach(c) && !c.Casting && c.Mp >= 700;
        beam.OGcd(A(24300)).When(c => CanBeam(c) && !c.Buff(S(2611)) && c.Ready(A(24318)));
        beam.Gcd(A(24318)).When(CanBeam);

        var raise = AddHealingButton(A(24287), "Swiftcast and Egeiro",
            "Select a fallen ally. Swiftcast, then Egeiro. Stand still to raise without Swiftcast.");
        static bool CanRaise(RotationContext c) => Ally(c) && c.Snapshot.TargetIsDead && !c.Casting
            && !c.Snapshot.TargetHasPendingRaise && c.Mp >= 2400;
        raise.OGcd(A(7561)).When(c => CanRaise(c) && !c.Buff(S(167)) && c.Ready(A(24287)));
        raise.Gcd(A(24287)).When(c => CanRaise(c) && (!c.Moving || c.Buff(S(167))));
    }
}
