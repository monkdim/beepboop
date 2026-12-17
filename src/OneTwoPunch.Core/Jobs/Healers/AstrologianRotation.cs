using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Model;

namespace OneTwoPunch.Core.Jobs.Healers;

public sealed class AstrologianRotation : JobRotationBase
{
    private static readonly ActionRef[] Actions =
    [
        new(3596, "Malefic", ActionKind.Gcd, 1),
        new(3598, "Malefic II", ActionKind.Gcd, 54),
        new(7442, "Malefic III", ActionKind.Gcd, 64),
        new(16555, "Malefic IV", ActionKind.Gcd, 72),
        new(25871, "Fall Malefic", ActionKind.Gcd, 82),
        new(3615, "Gravity", ActionKind.Gcd, 45),
        new(25872, "Gravity II", ActionKind.Gcd, 82),
        new(3599, "Combust", ActionKind.Gcd, 4),
        new(3608, "Combust II", ActionKind.Gcd, 46),
        new(16554, "Combust III", ActionKind.Gcd, 72),
        new(37017, "Astral Draw", ActionKind.OGcd, 30),
        new(37018, "Umbral Draw", ActionKind.OGcd, 30),
        new(37019, "Play I", ActionKind.OGcd, 30),
        new(37020, "Play II", ActionKind.OGcd, 30),
        new(37021, "Play III", ActionKind.OGcd, 30),
        new(37023, "The Balance", ActionKind.OGcd, 30),
        new(37024, "The Arrow", ActionKind.OGcd, 30),
        new(37025, "The Spire", ActionKind.OGcd, 30),
        new(37026, "The Spear", ActionKind.OGcd, 30),
        new(37027, "The Bole", ActionKind.OGcd, 30),
        new(37028, "The Ewer", ActionKind.OGcd, 30),
        new(16552, "Divination", ActionKind.OGcd, 50),
        new(37022, "Minor Arcana", ActionKind.OGcd, 70),
        new(7444, "Lord of Crowns", ActionKind.OGcd, 70),
        new(7445, "Lady of Crowns", ActionKind.OGcd, 70),
        new(37029, "Oracle", ActionKind.OGcd, 92),
        new(7562, "Lucid Dreaming", ActionKind.OGcd, 14),
        new(3594, "Benefic", ActionKind.Gcd, 2),
        new(3610, "Benefic II", ActionKind.Gcd, 26),
        new(3595, "Aspected Benefic", ActionKind.Gcd, 34),
        new(3600, "Helios", ActionKind.Gcd, 10),
        new(3601, "Aspected Helios", ActionKind.Gcd, 40),
        new(37030, "Helios Conjunction", ActionKind.Gcd, 96),
        new(3614, "Essential Dignity", ActionKind.OGcd, 15),
        new(16556, "Celestial Intersection", ActionKind.OGcd, 74),
        new(16553, "Celestial Opposition", ActionKind.OGcd, 60),
        new(3613, "Collective Unconscious", ActionKind.OGcd, 58),
        new(8324, "Stellar Detonation", ActionKind.OGcd, 62),
        new(7439, "Earthly Star", ActionKind.OGcd, 62),
        new(16558, "Horoscope", ActionKind.OGcd, 76),
        new(25875, "Microcosmos", ActionKind.OGcd, 90)
    ];
    private static readonly StatusRef[] Statuses =
    [
        new(838, "Combust"), new(843, "Combust II"), new(1881, "Combust III"),
        new(3893, "Divining"), new(1224, "Earthly Dominance"), new(1248, "Giant Dominance"),
        new(1890, "Horoscope"), new(1891, "Horoscope Helios"), new(2718, "Macrocosmos")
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

    public override uint JobId => 33;
    public override string Name => "Astrologian";
    public override bool AlwaysUseSingleTargetBelowAoeMinimum => true;
    public override float AoeRadius => 8;
    public override bool AoeIncludesHitboxRadius => false;
    public override bool AoeCenteredOnPlayer => false;
    public override ActionRef SingleTargetButton => A(3596);
    public override ActionRef AoeButton => A(3615);
    public override IReadOnlyList<ActionRef> AllActions => Actions;
    public override IReadOnlyList<StatusRef> AllStatuses => Statuses;

    public override ActionRef? BurstAction => A(16552);

    protected override void Build()
    {
        BuildRotation(SingleTarget, false);
        BuildRotation(Aoe, true);
        BuildHealingButtons();
    }

    private void BuildRotation(RotationPlan p, bool aoe)
    {
        ActionRef[] singleFiller = [A(3596), A(3598), A(7442), A(16555), A(25871)];
        ActionRef[] areaFiller = [A(3615), A(25872)];
        p.OGcd(A(16552)).When(c => c.HasTarget);
        p.OGcd(A(7439)).When(c => c.HasTarget && !c.Buff(S(1224)) && !c.Buff(S(1248)));
        p.OGcd(c => Card(c, 37019)).When(c => c.InCombat);
        p.OGcd(A(37029)).When(c => c.HasTarget && c.Buff(S(3893)));
        p.OGcd(A(7444)).When(c => c.HasTarget && c.Snapshot.TargetDistance <= 20 && Current(c, A(37022)).Id == 7444);
        p.OGcd(A(8324)).When(c => c.HasTarget && c.Buff(S(1248)));
        p.OGcd(A(7445)).When(c => c.InCombat && Current(c, A(37022)).Id == 7445);
        p.OGcd(c => Card(c, 37020)).When(c => c.InCombat);
        p.OGcd(c => Card(c, 37021)).When(c => c.InCombat);
        p.OGcd(c => Current(c, A(37017)))
            .When(c => c.InCombat && Card(c, 37019) is null
                && Card(c, 37020) is null && Card(c, 37021) is null);
        p.OGcd(A(7562)).When(c => c.InCombat && c.Mp < 7000);
        if (!aoe)
        {
            p.Gcd(A(3599)).When(c => c.HasTarget && c.Level >= 4 && c.Level < 46 && c.DotExpiring(S(838)));
            p.Gcd(A(3608)).When(c => c.HasTarget && c.Level >= 46 && c.Level < 72 && c.DotExpiring(S(843)));
            p.Gcd(A(16554)).When(c => c.HasTarget && c.Level >= 72 && c.Level < 255 && c.DotExpiring(S(1881)));
        }
        if (aoe)
            p.Gcd(c => Highest(c, areaFiller)).When(c => c.HasTarget);
        p.Gcd(c => Highest(c, singleFiller));
    }

    private void BuildHealingButtons()
    {
        var singleBurst = AddExtraButton(A(3594), "Single-target burst heal",
            "Benefic: Essential Dignity, then Celestial Intersection, then Benefic II or Benefic. Uses your selected ally.").Plan;
        singleBurst.OGcd(A(3614));
        singleBurst.OGcd(A(16556));
        singleBurst.Gcd(A(3610)).When(c => c.Has(A(3610)));
        singleBurst.Gcd(A(3594));

        var singleRegen = AddExtraButton(A(3595), "Single-target regen",
            "Aspected Benefic: Ewer when drawn, otherwise Aspected Benefic. Uses your selected ally.").Plan;
        singleRegen.OGcd(A(37028)).When(c => Card(c, 37021)?.Id == 37028);
        singleRegen.Gcd(A(3595));

        var groupBurst = AddExtraButton(A(3600), "Group burst heal",
            "Helios: prepared Microcosmos, Lady of Crowns, prepared Horoscope or Stellar Detonation, then Helios.").Plan;
        groupBurst.OGcd(A(25875)).When(c => c.Buff(S(2718)));
        groupBurst.OGcd(A(7445)).When(c => Current(c, A(37022)).Id == 7445);
        groupBurst.OGcd(A(16558)).When(c => c.Buff(S(1890)) || c.Buff(S(1891)));
        groupBurst.OGcd(A(8324)).When(c => c.Buff(S(1224)) || c.Buff(S(1248)));
        groupBurst.Gcd(A(3600));

        var groupRegen = AddExtraButton(A(3601), "Group regen",
            "Aspected Helios: Celestial Opposition, then Collective Unconscious, then Helios Conjunction or Aspected Helios. Another action ends Collective's channel.").Plan;
        groupRegen.OGcd(A(16553));
        groupRegen.OGcd(A(3613));
        groupRegen.Gcd(A(37030)).When(c => c.Has(A(37030)));
        groupRegen.Gcd(A(3601));
    }

    private ActionRef? Card(RotationContext context, uint slot)
    {
        var form = Current(context, A(slot));
        return AstrologianCardTarget.IsCard(form.Id) ? form : null;
    }
}
