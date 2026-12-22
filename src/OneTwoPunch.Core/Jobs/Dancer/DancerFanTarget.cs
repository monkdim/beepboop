namespace OneTwoPunch.Core.Jobs.Dancer;

public readonly record struct FanTargetCandidate(ulong Id, float Distance, bool Hostile, bool Targetable, bool Dead);

/// <summary>A fallback inside the pack being hit by Windmill, never a distant enemy.</summary>
public static class DancerFanTarget
{
    public static ulong Choose(ReadOnlySpan<FanTargetCandidate> candidates)
    {
        ulong best = 0;
        var distance = 5f;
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
