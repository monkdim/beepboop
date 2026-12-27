using FFXIVClientStructs.FFXIV.Client.Game;
using OneTwoPunch.Core.Model;
using OneTwoPunch.Core.Jobs.Healers;

namespace OneTwoPunch.Plugin.Services;

/// <summary>
/// <see cref="IActionState"/> over the game's own ActionManager.
/// <para>
/// Results are cached for the duration of one resolve. The engine asks about the same
/// action several times while walking a priority list, and the game is asked many times a
/// second just to draw an icon.
/// </para>
/// </summary>
public sealed unsafe class ActionStateAdapter : IActionState
{
    private readonly Dictionary<(uint Action, bool NearbyTargets), Entry> _cache = [];
    public bool UseNearbyTargets { get; set; }
    private byte _level = 1;
    private ulong _targetId = CombatSnapshot.NoTarget;

    /// <summary>The player's own object id - the right target for an action cast on yourself.</summary>
    private ulong _selfId = CombatSnapshot.NoTarget;

    /// <summary>
    /// The recast group the job's own basic weaponskill sits in - which is to say, the global
    /// cooldown - and how much of it is left. Both read once per frame from the game rather
    /// than hard-coded, so the comparison below is against whatever index this build uses.
    /// </summary>
    private int _globalGroup = -1;

    private float _globalRemaining;

    private readonly Dictionary<uint, uint> _forms = [];

    private readonly record struct Entry(
        bool Unlocked,
        float Cooldown,
        int Charges,
        int MaxCharges,
        bool Usable,
        bool UsableIgnoringRecast,
        int Refusal,
        int RefusalIgnoringRecast,
        float TimeToFullCharges = float.PositiveInfinity);

    /// <summary>
    /// How to ask the game what an action currently resolves to. Set by the plugin to
    /// <c>ActionReplacer.CurrentFormOf</c>, which goes through the hook's <em>original</em>
    /// function rather than our detour - asking our own answer would be circular, and on the
    /// host action it would recurse.
    /// </summary>
    public Func<uint, uint>? FormResolver { get; set; }

    /// <summary>Drops the cache. Called once per resolve.</summary>
    /// <param name="gcdProbe">
    /// The job's basic weaponskill, used only to learn which recast group is the global.
    /// </param>
    /// <param name="selfId">
    /// The player's own object id, so an action cast on yourself can be asked about properly.
    /// </param>
    public void BeginFrame(byte level, ulong targetId, uint gcdProbe, ulong selfId)
    {
        _level = level;
        _targetId = targetId;
        _selfId = selfId;
        _cache.Clear();
        _forms.Clear();

        _globalGroup = -1;
        _globalRemaining = 0f;

        var manager = ActionManager.Instance();
        if (manager is null || gcdProbe == 0)
            return;

        var group = manager->GetRecastGroup((int)ActionType.Action, gcdProbe);
        if (group < 0)
            return;

        var detail = manager->GetRecastGroupDetail(group);
        if (detail is null)
            return;

        _globalGroup = group;
        _globalRemaining = detail->IsActive ? Math.Max(0f, detail->Total - detail->Elapsed) : 0f;
    }

    public bool IsUnlocked(uint actionId) => Lookup(actionId).Unlocked;

    public float CooldownRemaining(uint actionId) => Lookup(actionId).Cooldown;

    public int ChargesAvailable(uint actionId) => Lookup(actionId).Charges;

    public int MaxCharges(uint actionId) => Lookup(actionId).MaxCharges;

    public float TimeToFullCharges(uint actionId) => Lookup(actionId).TimeToFullCharges;

    public Func<bool>? CardTargetingAvailable { get; set; }
    public Func<bool>? GroundPlacementAvailable { get; set; }
    public Func<uint, ulong>? NearbyEnemyForAction { get; set; }

    public bool CanUse(uint actionId, bool ignoreRecast = false) =>
        (!AstrologianCardTarget.IsCard(actionId) || CardTargetingAvailable?.Invoke() == true)
        && (actionId is not (7439 or OneTwoPunch.Core.Jobs.Machinist.MachinistPvpRotation.BishopAutoturretId)
            || GroundPlacementAvailable?.Invoke() == true)
        && (ignoreRecast ? Lookup(actionId).UsableIgnoringRecast : Lookup(actionId).Usable);

    public int RefusalCode(uint actionId) => Lookup(actionId).Refusal;

    public int RefusalCode(uint actionId, bool ignoreRecast) =>
        ignoreRecast ? Lookup(actionId).RefusalIgnoringRecast : Lookup(actionId).Refusal;

    /// <summary>
    /// Cached per frame like everything else here. Ninja's mudra button asks this several
    /// times while walking its priority list, and the answer cannot change inside one frame.
    /// </summary>
    public uint CurrentFormOf(uint actionId)
    {
        if (FormResolver is null || actionId == 0)
            return actionId;

        if (_forms.TryGetValue(actionId, out var cached))
            return cached;

        var form = FormResolver(actionId);
        if (form == 0)
            form = actionId;

        _forms[actionId] = form;
        return form;
    }

    private Entry Lookup(uint actionId)
    {
        var key = (actionId, UseNearbyTargets);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        var entry = Read(actionId);
        _cache[key] = entry;
        return entry;
    }

    private Entry Read(uint actionId)
    {
        var manager = ActionManager.Instance();
        if (manager is null || actionId == 0)
            return new Entry(false, float.MaxValue, 0, 1, false, false, -1, -1);

        var maxCharges = (int)ActionManager.GetMaxCharges(actionId, _level);
        if (maxCharges < 1)
            maxCharges = 1;

        var recast = manager->GetRecastTime(ActionType.Action, actionId);
        var elapsed = manager->GetRecastTimeElapsed(ActionType.Action, actionId);
        var remaining = Math.Max(0f, recast - elapsed);

        int charges;
        if (maxCharges > 1)
        {
            // Charges refill one per (total recast / max charges).
            var perCharge = recast / maxCharges;
            charges = perCharge > 0f ? (int)(elapsed / perCharge) : 0;
            charges = Math.Clamp(charges, 0, maxCharges);

            if (charges > 0)
                remaining = 0f;
        }
        else
        {
            charges = remaining <= 0f ? 1 : 0;
        }

        // The authority on whether anything is actually on cooldown.
        //
        // GetRecastTimeElapsed reports zero for a group whose timer is not running, and zero
        // is also what it reports for an action used this instant - so the arithmetic above
        // cannot tell "never used" from "just used" and answers "a full recast to go" for
        // both. On a single-charge action that is mostly harmless, because the game refuses
        // it anyway and GetRecastTime tends to answer zero alongside. On a charged action it
        // is fatal: charges works out to elapsed/perCharge = 0, so the action reports no
        // charges and no rule can ever offer it.
        //
        // Ninja's mudras are the case that proved it, and the failure was a deadlock. Ten
        // holds two charges on a twenty second timer, and its group had never been started -
        // so it reported zero charges, so no rule suggested it, so it was never pressed, so
        // the group was never started. A recorded pull shows the button walking past Ten to
        // a Ninki spender three rules further down, in every weave window of eighty seconds.
        //
        // IsRecastTimerActive answers the question directly: not running means off cooldown,
        // with every charge in hand.
        if (!manager->IsRecastTimerActive(ActionType.Action, actionId))
        {
            remaining = 0f;
            charges = maxCharges;
        }

        // An action whose only timer is the global has no cooldown of its own, and the
        // arithmetic above measures the wrong thing for it.
        //
        // GetRecastTime answers with the action's own recast, and a handful of globals are
        // longer than the standard one: Pictomancer's three motifs are four seconds,
        // Rainbow Drip is six, Viper's coils and Summoner's ruby casts are three, Monk's
        // Six-sided Star is five. The engine judges a global by whether it will be ready
        // when the current one ends, and the allowance it compares against is the global's
        // own remaining - so a four second recast measured against a two-and-a-half second
        // global reports "one and a half seconds to go" for the whole of every global and
        // is never offered. A recorded Pictomancer pull is the proof: sixty-two casts, not
        // one motif after the opener, and with no motif there is no muse, no hammer, no
        // portrait and no Star Prism - two thirds of the job, switched off by arithmetic.
        //
        // The honest answer is the group's own timer. GetRecastGroupDetail reports the
        // duration the group was actually set to by whatever was last cast, so a motif is
        // "ready by the next global" exactly when every other global is, and the priority
        // list gets to decide rather than the clock.
        //
        // Only actions whose *primary* group is the global qualify. An action with a real
        // cooldown of its own - Viper's Vicewinder, Ninja's mudras - carries that as its
        // primary group and the global as an additional one, so it is left alone. No action
        // in the game's table has it the other way around.
        if (_globalGroup >= 0 && maxCharges <= 1
            && manager->GetRecastGroup((int)ActionType.Action, actionId) == _globalGroup)
        {
            remaining = _globalRemaining;
            charges = remaining <= 0f ? 1 : 0;
        }

        // GetActionStatus reports 0 when the game would accept the action right now. This is
        // what keeps a suggestion from ever being something that just makes an error noise:
        // out of range, wrong target, not enough resource, not learned.
        // With the target. The parameter defaults to E0000000 - "no target" - and asking
        // whether a targeted action is usable on nothing always answers no, which silently
        // made every rule in every job unmatchable and left the button on its base attack.
        var nearby = UseNearbyTargets ? NearbyEnemyForAction?.Invoke(actionId) ?? 0 : 0;
        var actionTarget = nearby != 0 ? nearby : _targetId;
        var status = manager->GetActionStatus(ActionType.Action, actionId, actionTarget);

        // Asked again as the action would actually be used, when the target was the problem.
        //
        // Ninja's mudras proved that asking the wrong question is possible: Ten is cast on
        // yourself, and handing the game a hostile target and asking whether it would accept
        // a self-targeted action gets the honest answer - no, not at that.
        //
        // The retry used to pass "no target", which is a third wrong question rather than the
        // right one. An action that targets you wants *you*, and E0000000 is the absence of a
        // target rather than a stand-in for yourself, so the game refused that ask too and
        // the retry never rescued anything. A recorded Pictomancer pull draws it exactly:
        // across forty-one casts the only two actions that ever read usable are Mog of the
        // Ages and Rainbow Drip - the only two in the probe that target an enemy. The three
        // motifs and the three muses, every one of them CanTargetSelf with CanTargetHostile
        // false, read refused in every frame of the fight, including the frames where the
        // canvas was empty, the global was up, and nothing else could have refused them.
        //
        // So the retry asks about the player. It cannot invent a usable action out of
        // nothing - one that genuinely needs a hostile target answers "invalid target" to
        // this ask and stays refused - and it is only ever consulted after the first ask has
        // already failed, so it can turn a no into a yes and never the other way round.
        status = RetryOnSelf(manager, actionId, status);

        // The same question with the recast and cast checks switched off. Choosing the next
        // global means asking "would this be legal apart from the things I am waiting out".
        //
        // checkCastingActive matters as much as checkRecastActive on a caster: mid-cast the
        // game answers no to every spell, because you cannot start one while another is
        // going off. A recorded Black Mage pull is full of "nothing to suggest" for exactly
        // the length of each cast - the button dropping back to Fire I while Fire IV was in
        // the air - because the look-ahead was asking whether the next spell could be cast
        // *now* rather than when the current one lands.
        //
        // It gets the same retry on the player, and it matters more here than above, because
        // this is the question every global is judged by. Rules for an off-global read the
        // instant answer; a rule for a global reads this one, so a self-targeted global that
        // only the retry can rescue was refused for the whole of every fight no matter what
        // the instant ask said.
        var statusIgnoringRecast = manager->GetActionStatus(
            ActionType.Action, actionId, actionTarget, checkRecastActive: false, checkCastingActive: false);

        if (statusIgnoringRecast != 0 && _selfId != CombatSnapshot.NoTarget && _selfId != _targetId)
        {
            var onSelf = manager->GetActionStatus(
                ActionType.Action, actionId, _selfId, checkRecastActive: false, checkCastingActive: false);

            if (onSelf == 0)
                statusIgnoringRecast = 0;
        }

        var usable = status == 0;

        // Learned is decided by level, not by the game's refusal code.
        //
        // This used to read "unlocked = status != 572", on the understanding that 572 means
        // "you have not learned this action". It does - but it is also what the game answers
        // for an action whose prerequisites are simply not met right now, and the same log
        // shows all of them: Kunai's Bane reads 572 for an entire pull at level 100 because
        // Shadow Walker is absent, Ten Chi Jin reads it for exactly as long as Kassatsu is
        // up, and Chi II reads it whenever no mudra sequence is running.
        //
        // Has() is built on this, so every one of those read as "the player does not have
        // this action" - which quietly took the wrong branch wherever a rule asks what the
        // player has. Ninja's own pooling is the visible one: with Has(Kunai's Bane) false it
        // measured the burst against Trick Attack instead, found nothing, and dumped Ninki at
        // the floor for the whole fight.
        //
        // The action tables carry a level for every action and a test pins them, so Has()
        // already asks the right question with "Level >= action.Level". Whether the game
        // would accept it this instant is a different question and CanUse answers it.
        const bool unlocked = true;

        return new Entry(
            unlocked, remaining, charges, maxCharges, usable, statusIgnoringRecast == 0,
            (int)status, (int)statusIgnoringRecast,
            charges == maxCharges ? 0f : Math.Max(0f, recast - elapsed));
    }

    /// <summary>
    /// The refusal asked again about the player, for an action that is cast on yourself.
    /// Returns zero - accepted - only when the game says so; anything else keeps the original
    /// refusal, so this can rescue an answer but never spoil one.
    /// </summary>
    private uint RetryOnSelf(ActionManager* manager, uint actionId, uint refused)
    {
        if (refused == 0 || _selfId == CombatSnapshot.NoTarget || _selfId == _targetId)
            return refused;

        return manager->GetActionStatus(ActionType.Action, actionId, _selfId) == 0 ? 0u : refused;
    }
}
