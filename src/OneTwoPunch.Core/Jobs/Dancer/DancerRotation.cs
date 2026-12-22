using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Model;
using A = OneTwoPunch.Core.Jobs.Dancer.DancerActions;

namespace OneTwoPunch.Core.Jobs.Dancer;

/// <summary>Level-synced damage priorities. Dances follow the live gauge, not a timed script.</summary>
public sealed class DancerRotation : JobRotationBase
{
    public override uint JobId => 38;
    public override string Name => "Dancer";
    public override ActionRef SingleTargetButton => A.Cascade;
    public override ActionRef AoeButton => A.Windmill;
    public override float AoeRadius => 5f;
    public override bool AoeCenteredOnPlayer => true;
    public override WeaveStyle MinimumWeaveStyle => WeaveStyle.Double;
    public override IReadOnlyList<ActionRef> AllActions => A.All;
    public override IReadOnlyList<StatusRef> AllStatuses => A.AllStatuses;
    public override StatusRef? BurstStatus => A.TechnicalFinishBuff;
    public override ActionRef? BurstAction => A.Devilment;

    public override string DescribeGauge(CombatSnapshot s) =>
        $"feathers={s.Gauges.Dancer.Feathers} esprit={s.Gauges.Dancer.Esprit} " +
        $"dancing={s.Gauges.Dancer.Dancing} steps={s.Gauges.Dancer.CompletedSteps} next={s.Gauges.Dancer.NextStep} " +
        $"combo={s.LastComboAction}:{s.ComboTimeRemaining:0.0}s target={s.HasTarget}/{s.TargetIsHostile}";

    public override string DescribeReadiness(CombatSnapshot s, IActionState actions) =>
        string.Join(" | ", new[] { A.Windmill, A.Bladeshower, A.RisingWindmill, A.Bloodshower,
            A.FanDance, A.FanDanceII, A.FanDanceIII, A.FanDanceIV, A.SaberDance,
            A.StarfallDance, A.LastDance, A.DanceOfTheDawn }
            .Where(a => s.Level >= a.Level).Select(a => Probe(actions, a)));

    protected override void Build()
    {
        BuildDamage(SingleTarget, false);
        BuildDamage(Aoe, true);
    }

    private void BuildDamage(RotationPlan p, bool aoe)
    {
        // Self-centered damage works with no enemy selected. The global downtime flag
        // describes the selected target, so it cannot gate Windmill's combo or procs.
        Func<RotationContext, bool> attacking = aoe ? AreaAttacking : Attacking;
        // Below 70 Devilment stands alone; afterwards it follows Technical Finish.
        p.OGcd(A.Devilment).When(c => attacking(c) && c.InCombat &&
            (!c.Has(A.TechnicalStep) || c.Buff(A.TechnicalFinishBuff)))
            .Because("align Devilment with Technical Finish");
        p.OGcd(A.FanDanceIV).When(c => attacking(c) && c.Buff(A.FourfoldFanDance));
        p.OGcd(A.FanDanceIII).When(c => attacking(c) && c.Buff(A.ThreefoldFanDance));
        p.OGcd(A.Flourish).When(c => attacking(c) && c.InCombat
            && !c.Buff(A.ThreefoldFanDance) && !c.Buff(A.FourfoldFanDance)
            && !c.Buff(A.FinishingMoveReady)
            && (!c.Has(A.TechnicalStep) || Burst(c) || c.Cd(A.TechnicalStep) > 10f)
            && (!c.Buff(A.TechnicalFinishBuff) || !c.Buff(A.FlourishingFinish)))
            .Because("Flourish after Tillana; do not overwrite stored finishers");
        p.OGcd(c => aoe && c.Has(A.FanDanceII) ? A.FanDanceII : A.FanDance)
            .When(c => attacking(c)
            && c.Dnc.Feathers > 0 && !c.Buff(A.ThreefoldFanDance)
            && (c.Dnc.Feathers == 4 || Burst(c) || !c.Has(A.Devilment)))
            .Because("spend feathers in buffs or before overcapping");

        p.Gcd(DanceAction).When(Dancing).Because("complete every step before finishing");
        // Establish Standard before the first Technical. Preparation also works pre-pull.
        p.Gcd(A.StandardStep).When(c => !Dancing(c) && !c.Buff(A.StandardFinishBuff)
            && !c.Buff(A.TechnicalFinishBuff) && !c.Buff(A.FinishingMoveReady)
            && (!c.InCombat || attacking(c)));
        p.Gcd(A.StarfallDance).When(c => attacking(c) && c.Buff(A.FlourishingStarfall)
            && c.BuffTime(A.FlourishingStarfall) <= c.GcdTotal + 0.5f);
        p.Gcd(A.LastDance).When(c => attacking(c) && c.Buff(A.LastDanceReady)
            && c.BuffTime(A.LastDanceReady) <= c.GcdTotal + 0.5f);
        p.Gcd(A.TechnicalStep).When(c => attacking(c) && c.InCombat)
            .Because("keep the two-minute raid buff on time");

        // Spend existing gauge before Tillana, or use Tillana to fund Dawn at zero gauge.
        p.Gcd(A.DanceOfTheDawn).When(c => attacking(c)
            && c.Buff(A.DanceOfTheDawnReady) && c.Dnc.Esprit >= 50);
        p.Gcd(A.SaberDance).When(c => attacking(c) && c.Dnc.Esprit >= 80)
            .Because("make room before the next Esprit gain");
        p.Gcd(A.Tillana).When(c => attacking(c) && c.Buff(A.FlourishingFinish)
            && (c.Dnc.Esprit < 50 || c.BuffTime(A.FlourishingFinish) <= c.GcdTotal + 0.5f));
        p.Gcd(A.LastDance).When(c => attacking(c) && c.Buff(A.LastDanceReady)
            && (Burst(c) || !TechnicalSoon(c) || c.BuffTime(A.LastDanceReady) < c.Cd(A.TechnicalStep) + 9f));
        p.Gcd(A.FinishingMove).When(c => attacking(c) && c.Buff(A.FinishingMoveReady)
            && !c.Buff(A.LastDanceReady)).Because("instant Standard refresh after spending Last Dance");
        p.Gcd(A.StarfallDance).When(c => attacking(c) && c.Buff(A.FlourishingStarfall));
        p.Gcd(A.SaberDance).When(c => attacking(c) && c.Dnc.Esprit >= 50
            && (Burst(c) || c.Buff(A.FlourishingFinish)));
        p.Gcd(A.StandardStep).When(c => !Dancing(c) && !c.Buff(A.FinishingMoveReady)
            && (!c.InCombat || attacking(c)));

        p.Gcd(aoe ? A.Bloodshower : A.Fountainfall).When(c => attacking(c)
            && (c.Buff(A.SilkenFlow) || c.Buff(A.FlourishingFlow)));
        p.Gcd(aoe ? A.RisingWindmill : A.ReverseCascade).When(c => attacking(c)
            && (c.Buff(A.SilkenSymmetry) || c.Buff(A.FlourishingSymmetry)));
        p.Gcd(c => aoe && c.Has(A.Windmill) ? A.Bladeshower : A.Fountain)
            .When(c => attacking(c) && c.ComboIs(aoe && c.Has(A.Windmill) ? A.Windmill : A.Cascade));
        p.Gcd(c => aoe && c.Has(A.Windmill) ? A.Windmill : A.Cascade).When(attacking);
    }

    private static bool Dancing(RotationContext c) => c.Dnc.Dancing
        || c.Buff(A.StandardStepBuff) || c.Buff(A.TechnicalStepBuff);
    private static bool Attacking(RotationContext c) => !Dancing(c) && c.HasTarget && !c.Downtime;
    private static bool AreaAttacking(RotationContext c) => Attacking(c)
        || (!Dancing(c) && c.InCombat && c.Snapshot.EnemiesInAoeRange > 0);
    private static bool Burst(RotationContext c) => c.Buff(A.TechnicalFinishBuff) || c.Buff(A.DevilmentBuff);
    private static bool TechnicalSoon(RotationContext c) => c.Has(A.TechnicalStep) && c.Cd(A.TechnicalStep) <= 10f;

    private ActionRef? DanceAction(RotationContext c)
    {
        var technical = c.Buff(A.TechnicalStepBuff);
        var standard = c.Buff(A.StandardStepBuff);
        // Gauge and status packets can arrive on different frames. Consult the native
        // button form as well, rather than interpreting an unknown dance as Standard.
        if (!technical && !standard)
        {
            var form = c.CurrentFormOf(A.TechnicalStep);
            technical = form is 16004 or 16193 or 16194 or 16195 or 16196;
            standard = c.CurrentFormOf(A.StandardStep) is 16003 or 16191 or 16192;
        }
        var required = technical ? 4 : 2;
        if ((technical || standard) && c.Dnc.CompletedSteps >= required)
        {
            var host = technical ? A.TechnicalStep : A.StandardStep;
            var form = Current(c, host);
            return form.Id != host.Id ? form : technical ? A.TechnicalFinish : A.StandardFinish;
        }
        return c.Dnc.NextStep switch
        {
            15999 => A.Emboite,
            16000 => A.Entrechat,
            16001 => A.Jete,
            16002 => A.Pirouette,
            _ => null,
        };
    }
}
