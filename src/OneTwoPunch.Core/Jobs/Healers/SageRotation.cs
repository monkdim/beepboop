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
        new(24286, "Prognosis", ActionKind.Gcd, 10),
        new(24288, "Physis", ActionKind.OGcd, 20),
        new(24302, "Physis II", ActionKind.OGcd, 60),
        new(24294, "Soteria", ActionKind.OGcd, 35),
        new(24296, "Druochole", ActionKind.OGcd, 45),
        new(24299, "Ixochole", ActionKind.OGcd, 52)
    ];
    private static readonly StatusRef[] Statuses =
    [
        new(2614, "Eukrasian Dosis"), new(2615, "Eukrasian Dosis II"), new(2616, "Eukrasian Dosis III"),
        new(2606, "Eukrasia"), new(3897, "Eukrasian Dyskrasia"), new(2605, "Kardion"), new(2610, "Soteria")
    ];
    private static readonly Dictionary<uint, ActionRef> ById = Actions.ToDictionary(a => a.Id);
    private static readonly Dictionary<uint, StatusRef> StatusById = Statuses.ToDictionary(s => s.Id);
    private static ActionRef A(uint id) => ById[id];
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
    private static bool Prepared(RotationContext c) => c.Has(A(24290))
        && (c.Snapshot.Gauges.Sage.Eukrasia || c.Buff(S(2606)) || c.CurrentFormOf(A(24284)) == 24291
            || c.CurrentFormOf(A(24286)) is 24292 or 37034);

    private void BuildRotation(RotationPlan p, bool aoe)
    {
        ActionRef[] singleFiller = [A(24283), A(24306), A(24312)];
        ActionRef[] areaFiller = [A(24297), A(24315)];
        ActionRef[] singleDot = [A(24293), A(24308), A(24314)];
        ActionRef[] phlegma = [A(24289), A(24307), A(24313)];
        p.OGcd(A(37033)).When(c => c.HasTarget && !c.Downtime && !Prepared(c));
        p.OGcd(A(7562)).When(c => c.InCombat && c.Mp < 7000 && !Prepared(c));

        bool AreaDot(RotationContext c) => aoe && c.Has(A(37032)) && c.Snapshot.EnemiesInAoeRange > 0
            && (!c.HasTarget || c.Snapshot.TargetDistance <= AoeRadius);
        // The two DoTs overwrite one another. Only start Eukrasia when a
        // selected enemy gives us a real timer to check.
        p.Gcd(A(24290)).When(c => c.HasTarget && !c.Downtime && !Prepared(c)
            && c.DotExpiring(c.Level >= 82 ? S(2616) : c.Level >= 72 ? S(2615) : S(2614))
            && c.DotExpiring(S(3897)) && (!aoe || !c.Has(A(24297)) || AreaDot(c)));
        p.Gcd(c => AreaDot(c) ? A(37032) : Highest(c, singleDot))
            .When(c => Prepared(c) && (c.HasTarget || AreaDot(c)));
        p.Gcd(c => Highest(c, phlegma))
            .When(c => c.HasTarget && c.Snapshot.TargetDistance <= 6 && !Prepared(c));
        p.Gcd(c => c.Has(A(24316)) ? A(24316) : A(24304))
            .When(c => c.HasTarget && !Prepared(c) && c.Snapshot.Gauges.Sage.Addersting > 0
                && (aoe ? c.Snapshot.TargetDistance <= AoeRadius : c.Moving));
        if (aoe)
            p.Gcd(c => Highest(c, areaFiller)).When(c => c.Snapshot.EnemiesInAoeRange > 0 && !Prepared(c));
        p.Gcd(c => Highest(c, singleFiller)).When(c => !Prepared(c));
    }

    private void BuildHealingButtons()
    {
        // Keep Diagnosis and Prognosis free for manual shields. Their native
        // forms change under Eukrasia even if the base ID is requested.
        var single = AddHealingButton(A(24296), "Single-target burst heal",
            "Druochole with Addersgall, then Diagnosis unless Eukrasia is prepared.");
        single.OGcd(A(24296)).When(c => c.Snapshot.Gauges.Sage.Addersgall > 0);
        single.Gcd(A(24284)).When(c => !Prepared(c));

        var sustain = AddHealingButton(A(24294), "Single-target sustain",
            "Soteria boosts damage-triggered healing on your selected Kardia partner. Never moves Kardia.");
        // TargetStatuses only contains effects applied by this player.
        sustain.OGcd(A(24294)).When(c => c.Snapshot.HasTarget && !c.Snapshot.TargetIsHostile
            && c.Debuff(S(2605)) && !c.Buff(S(2610)));

        var group = AddHealingButton(A(24299), "Group burst heal",
            "Ixochole with Addersgall, then Prognosis unless Eukrasia is prepared.");
        group.OGcd(A(24299)).When(c => c.Snapshot.Gauges.Sage.Addersgall > 0);
        group.Gcd(A(24286)).When(c => !Prepared(c));

        var regen = AddHealingButton(A(24288), "Group regen",
            "Physis II or Physis. Waits on cooldown and never spends a shield or mitigation.");
        regen.OGcd(c => c.Has(A(24302)) ? A(24302) : A(24288));
    }
}
