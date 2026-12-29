using OneTwoPunch.Core.Model;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;

namespace OneTwoPunch.Core.Jobs.Samurai;

/// <summary>Bridge a blank combo read through the next weaponskill's queue window.</summary>
internal sealed class SamuraiCombo
{
    private uint _sent;
    private double _until;
    private double _now;
    private float _gcd;
    private byte _level;
    private bool _inCombat;

    public void Clear() => _sent = 0;

    // UseActionLocation advanced the outgoing sequence. An icon, a button
    // preview or a press merely entering the queue cannot start a combo.
    public void Sent(uint id)
    {
        _sent = id == A.Hakaze.Id || id == A.Gyofu.Id || id == A.Jinpu.Id || id == A.Shifu.Id
            ? id : 0;
        _until = _now + _gcd + 0.75;
    }

    public (uint Action, float Remaining) Observe(CombatSnapshot s)
    {
        if (s.Now < _now || s.Now >= _until || s.Level != _level || s.PlayerHpFraction <= 0
            || _inCombat && !s.InCombat)
            Clear();
        _level = s.Level;
        _inCombat = s.InCombat;
        _now = s.Now;
        _gcd = Math.Clamp(s.GcdTotal, 1.5f, 2.5f);

        // Respect the game when it provides a combo. Swapping enemies alone
        // doesn't cancel it. Never extend the expiry by polling the preview.
        if (_sent == 0 || s.ComboTimeRemaining > 0 && s.LastComboAction != 0)
            return default;
        return (_sent, (float)(_until - s.Now));
    }
}
