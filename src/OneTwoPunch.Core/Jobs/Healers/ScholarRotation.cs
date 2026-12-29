using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Model;

namespace OneTwoPunch.Core.Jobs.Healers;

public sealed class ScholarRotation : JobRotationBase
{
    private static readonly ActionRef[] Actions =
    [
        new(17869, "Ruin", ActionKind.Gcd, 1),
        new(3584, "Broil", ActionKind.Gcd, 54),
        new(7435, "Broil II", ActionKind.Gcd, 64),
        new(16541, "Broil III", ActionKind.Gcd, 72),
        new(25865, "Broil IV", ActionKind.Gcd, 82),
        new(16539, "Art of War", ActionKind.Gcd, 46),
        new(25866, "Art of War II", ActionKind.Gcd, 82),
        new(17864, "Bio", ActionKind.Gcd, 2),
        new(17865, "Bio II", ActionKind.Gcd, 26),
        new(16540, "Biolysis", ActionKind.Gcd, 72),
        new(7436, "Chain Stratagem", ActionKind.OGcd, 66),
        new(37012, "Baneful Impaction", ActionKind.OGcd, 92),
        new(17870, "Ruin II", ActionKind.Gcd, 38),
        new(7562, "Lucid Dreaming", ActionKind.OGcd, 14),
        new(166, "Aetherflow", ActionKind.OGcd, 45),
        new(167, "Energy Drain", ActionKind.OGcd, 45),
        new(190, "Physick", ActionKind.Gcd, 4),
        new(189, "Lustrate", ActionKind.OGcd, 45),
        new(7437, "Aetherpact", ActionKind.OGcd, 70),
        new(16537, "Whispering Dawn", ActionKind.OGcd, 20),
        new(16543, "Fey Blessing", ActionKind.OGcd, 76),
        new(3583, "Indomitability", ActionKind.OGcd, 52),
        new(3586, "Emergency Tactics", ActionKind.OGcd, 58),
        new(186, "Succor", ActionKind.Gcd, 35),
        new(37013, "Concitation", ActionKind.Gcd, 96),
        new(37016, "Accession", ActionKind.Gcd, 100)
    ];
    private static readonly StatusRef[] Statuses =
    [
        new(179, "Bio"), new(189, "Bio II"), new(1895, "Biolysis"), new(3882, "Impact Imminent"),
        new(791, "Dissipation"), new(792, "Emergency Tactics"), new(1896, "Recitation"),
        new(3884, "Seraphism")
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

    public override uint JobId => 28;
    public override string Name => "Scholar";
    public override float AoeRadius => 5;
    public override bool AoeCenteredOnPlayer => true;
    public override bool AlwaysUseSingleTargetBelowAoeMinimum => true;
    public override ActionRef SingleTargetButton => A(17869);
    public override ActionRef AoeButton => A(16539);
    public override IReadOnlyList<ActionRef> AllActions => Actions;
    public override IReadOnlyList<StatusRef> AllStatuses => Statuses;

    public override ActionRef? BurstAction => A(7436);

    public override string DescribeGauge(CombatSnapshot s) =>
        $"flow={s.Gauges.Scholar.Aetherflow} fairy={s.Gauges.Scholar.FairyGauge} seraph={s.Gauges.Scholar.SeraphActive}";

    protected override void Build()
    {
        BuildRotation(SingleTarget, false);
        BuildRotation(Aoe, true);
        BuildHealingButtons();
    }

    private void BuildRotation(RotationPlan p, bool aoe)
    {
        ActionRef[] singleFiller = [A(17869), A(3584), A(7435), A(16541), A(25865)];
        ActionRef[] areaFiller = [A(16539), A(25866)];
        p.OGcd(A(37012)).When(c => c.HasTarget && !c.Downtime
            && (c.Buff(S(3882)) || c.CurrentFormOf(A(7436)) == 37012));
        p.OGcd(A(7436)).When(c => c.HasTarget && !c.Downtime && !c.Buff(S(3882)));
        p.OGcd(A(166)).When(c => c.InCombat && c.Snapshot.Gauges.Scholar.Aetherflow == 0
            && (c.HasTarget && !c.Downtime || aoe && c.Snapshot.EnemiesInAoeRange > 0));
        p.OGcd(A(167)).When(c => c.InCombat && c.HasTarget && !c.Downtime && c.Snapshot.Gauges.Scholar.Aetherflow > 0);
        p.OGcd(A(7562)).When(c => c.InCombat && c.Mp < 7000);
        bool UseDot(RotationContext c) => c.HasTarget && (!aoe || !c.Has(A(16539)));
        p.Gcd(A(17864)).AtLevel(2, 25).When(c => UseDot(c) && c.DotExpiring(S(179)));
        p.Gcd(A(17865)).AtLevel(26, 71).When(c => UseDot(c) && c.DotExpiring(S(189)));
        p.Gcd(A(16540)).When(c => UseDot(c) && c.DotExpiring(S(1895)));
        if (aoe)
            p.Gcd(c => Highest(c, areaFiller)).When(c => c.Snapshot.EnemiesInAoeRange > 0);
        p.Gcd(A(17870)).When(c => c.Moving);
        p.Gcd(c => Highest(c, singleFiller));
    }

    public const uint DissolveUnion = 7869;

    // Aetherpact becomes Dissolve Union. Both fairy commands would also
    // interrupt a live tether, so prefer a different heal while it is up.
    private static bool FairyAvailable(RotationContext c) =>
        !c.Buff(S(791)) && c.CurrentFormOf(A(7437)) != DissolveUnion;

    private static ActionRef ConvertedHeal(RotationContext c)
    {
        if (c.Has(A(37016)) && (c.Buff(S(3884)) || c.CurrentFormOf(A(37013)) == 37016))
            return A(37016);
        return c.Has(A(37013)) ? A(37013) : A(186);
    }

    private static bool ConversionWillLast(RotationContext c)
    {
        // Account for a queued cast and leave half a second for confirmation.
        // Only rely on instant Accession if Seraphism will still be up.
        var wait = c.GcdRemaining + 0.5f;
        var instant = c.BuffTime(S(3884)) > wait && c.Has(A(37016));
        return !c.Casting && (c.Mp >= 900 || c.Buff(S(1896)))
            && c.BuffTime(S(792)) > wait + (instant ? 0 : 2f);
    }

    private void BuildHealingButtons()
    {
        var single = AddHealingButton(A(190), "Single-target burst heal",
            "Lustrate with Aetherflow, then Physick on your selected ally.");
        single.OGcd(A(189)).When(c => c.Snapshot.Gauges.Scholar.Aetherflow > 0);
        single.Gcd(A(190));

        var sustain = AddHealingButton(A(7437), "Single-target regen",
            "Start Fey Union on your selected ally with 10 faerie gauge. Repeated presses leave the tether alone.");
        sustain.OGcd(A(7437)).When(c => c.Snapshot.HasTarget && !c.Snapshot.TargetIsHostile
            && c.Snapshot.Gauges.Scholar.FairyGauge >= 10 && !c.Snapshot.Gauges.Scholar.SeraphActive
            && FairyAvailable(c));

        var group = AddHealingButton(A(3583), "Group burst heal",
            "Fey Blessing, Indomitability, then Emergency Tactics. Press again for a converted group heal. No plain shields.");
        // Finish a prepared conversion first, even if another cooldown just
        // returned. Never issue the spell without its confirmed conversion.
        group.Gcd(ConvertedHeal).When(ConversionWillLast);
        group.OGcd(A(16543)).When(c => FairyAvailable(c) && !c.Snapshot.Gauges.Scholar.SeraphActive);
        group.OGcd(A(3583)).When(c => c.Snapshot.Gauges.Scholar.Aetherflow > 0 || c.Buff(S(1896)));
        group.OGcd(A(3586)).When(c => !c.Buff(S(792)) && c.Mp >= 900 && c.Ready(ConvertedHeal(c)));

        var regen = AddHealingButton(A(16537), "Group regen",
            "Whispering Dawn or Angel's Whisper with Seraph. Waits during Fey Union or on cooldown.");
        regen.OGcd(A(16537)).When(FairyAvailable);
    }
}
