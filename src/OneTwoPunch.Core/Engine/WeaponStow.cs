using OneTwoPunch.Core.Model;

namespace OneTwoPunch.Core.Engine;

/// <summary>Allows one sheath per action, after its animation and before the next action queue window.</summary>
public sealed class WeaponStow
{
    private bool _pending;
    private double _lastActionAt;

    public void ActionUsed(double now)
    {
        _pending = true;
        _lastActionAt = now;
    }

    public void Reset() => _pending = false;

    public bool ShouldStow(CombatSnapshot snapshot, Suggestion? suggestion, bool actionQueued) =>
        _pending
        && snapshot.Now - _lastActionAt >= 0.2
        && !snapshot.IsCasting
        && snapshot.AnimationLock <= 0
        && snapshot.GcdRemaining > 0.5f
        && !actionQueued
        && suggestion is { Kind: ActionKind.Gcd, PotionPrompt: false };
}
