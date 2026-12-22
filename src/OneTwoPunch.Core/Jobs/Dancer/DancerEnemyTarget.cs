namespace OneTwoPunch.Core.Jobs.Dancer;

public readonly record struct DancerEnemyCandidate(ulong Id, float Distance, bool Hostile, bool Targetable, bool Dead);

/// <summary>A fallback inside the pack being hit by Windmill, never a distant enemy.</summary>
public static class DancerEnemyTarget
{
    public const float Radius = 5f;

    public static bool IsTargetedDamage(uint id) =>
        id == DancerActions.Cascade.Id || id == DancerActions.Fountain.Id
        || id == DancerActions.ReverseCascade.Id || id == DancerActions.Fountainfall.Id
        || id == DancerActions.FanDance.Id || id == DancerActions.FanDanceIII.Id
        || id == DancerActions.FanDanceIV.Id || id == DancerActions.SaberDance.Id
        || id == DancerActions.StarfallDance.Id || id == DancerActions.LastDance.Id
        || id == DancerActions.DanceOfTheDawn.Id;

    public static ulong Choose(ReadOnlySpan<DancerEnemyCandidate> candidates)
    {
        ulong best = 0;
        var distance = Radius;
        foreach (var candidate in candidates)
        {
            if (candidate.Id is 0 or 0xE0000000 || !candidate.Hostile || !candidate.Targetable || candidate.Dead
                || !float.IsFinite(candidate.Distance) || candidate.Distance < 0 || candidate.Distance > distance)
                continue;
            if (candidate.Distance == distance && best != 0 && candidate.Id > best)
                continue;
            best = candidate.Id;
            distance = candidate.Distance;
        }
        return best;
    }
}
