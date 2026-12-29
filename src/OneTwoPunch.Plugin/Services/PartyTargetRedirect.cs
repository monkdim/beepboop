using Dalamud.Hooking;
using Dalamud.Game.ClientState.Objects.Types;
using OneTwoPunch.Core.Jobs.Healers;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace OneTwoPunch.Plugin.Services;

/// <summary>
/// Routes AST cards from rotation buttons and optionally redirects Aetherial Manipulation.
/// <para>
/// Aetherial Manipulation teleports the Black Mage to a party member, so it needs one
/// targeted - and in the moment you want it, what is targeted is the boss. The usual answer
/// is a macro with a placeholder, which costs the player a second hotbar slot and a second
/// key. This does the same job on the key they already have.
/// </para>
/// <para>
/// It only ever edits a press the player made. The hook sits on UseAction, the function a
/// keypress enters, and changes one argument - who it is aimed at - before handing it
/// straight back to the game. Nothing is sent on anybody's behalf, no press is generated,
/// and a press with a party member already targeted is passed through untouched. That is
/// the same bargain as the icon: answer the question the game asked, do not ask one.
/// </para>
/// </summary>
public sealed unsafe class PartyTargetRedirect : IDisposable
{
    /// <summary>Aetherial Manipulation; the only non-card action this changes.</summary>
    private const uint AetherialManipulation = 155;

    /// <summary>The game's own "no target" sentinel.</summary>
    private const ulong NoTarget = 0xE000_0000;

    /// <summary>ClassJob.Role for a tank, from the game's own sheet.</summary>
    private const byte TankRole = 1;

    private readonly IGameInteropProvider _interop;
    private readonly IPluginLog _log;
    private readonly IPartyList _party;
    private readonly Func<bool> _enabled;
    private readonly Func<uint, uint> _cardForButton;
    private readonly Func<IBattleChara?> _player;

    private Hook<ActionManager.Delegates.UseAction>? _hook;
    private bool _unavailable;

    private long _redirected;

    public PartyTargetRedirect(
        IGameInteropProvider interop,
        IPluginLog log,
        IPartyList party,
        Func<bool> enabled, Func<uint, uint> cardForButton, Func<IBattleChara?> player)
    {
        _interop = interop;
        _log = log;
        _party = party;
        _enabled = enabled;
        _cardForButton = cardForButton;
        _player = player;
    }

    public bool IsActive => _hook is { IsEnabled: true };
    public Func<uint, uint>? GroundActionForButton { get; set; }
    public Func<uint, uint>? EnemyActionForButton { get; set; }
    public Func<uint, ulong>? NearbyEnemyForAction { get; set; }
    public Func<uint, bool>? IsIdleButton { get; set; }

    // A selected heal can itself be another button's host. Keep the original
    // press identifiable if the game adjusts that result again inside UseAction.
    [ThreadStatic] private static uint _pressedAction;
    internal static uint PressedAction => _pressedAction;

    /// <summary>How many presses have been pointed at a tank.</summary>
    public long TimesRedirected => _redirected;

    public bool Enable()
    {
        if (_unavailable)
            return false;

        try
        {
            if (_hook is null)
            {
                var address = ActionManager.Addresses.UseAction.Value;
                if (address == 0)
                    return false;

                _hook = _interop.HookFromAddress<ActionManager.Delegates.UseAction>(address, Detour);
                _log.Information("One Two Punch: hooked UseAction for party targeting at 0x{Address:X}.", address);
            }

            if (!_hook.IsEnabled)
                _hook.Enable();

            return true;
        }
        catch (Exception ex)
        {
            // Never worth the game. Without it the key behaves exactly as the game intends.
            _unavailable = true;
            _log.Error(ex, "One Two Punch: party targeting is unavailable; AST cards stay manual.");
            return false;
        }
    }

    public void Disable()
    {
        try
        {
            if (_hook is { IsEnabled: true })
                _hook.Disable();
        }
        catch (Exception ex)
        {
            _log.Error(ex, "One Two Punch: could not disable the party targeting hook.");
        }
    }

    private bool Detour(
        ActionManager* self,
        ActionType actionType,
        uint actionId,
        ulong targetId,
        uint extraParam,
        ActionManager.UseActionMode mode,
        uint comboRouteId,
        bool* outOptAreaTargeted)
    {
        try
        {
            // The displayed icon of an idle healing slot is its original
            // host. Do not let the native action bypass its conditions.
            if (actionType == ActionType.Action && IsIdleButton?.Invoke(actionId) == true)
            {
                if (outOptAreaTargeted != null)
                    *outOptAreaTargeted = false;
                return false;
            }

            var enemyAction = actionType == ActionType.Action ? EnemyActionForButton?.Invoke(actionId) ?? 0 : 0;
            if (enemyAction != 0)
            {
                var recipient = NearbyEnemyForAction?.Invoke(enemyAction) ?? 0;
                if (recipient != 0)
                {
                    // Resolve the recipient again at the actual press. Do not change the
                    // selected target, or issue a second action request.
                    actionId = enemyAction;
                    targetId = recipient;
                }
            }
            var groundAction = actionType == ActionType.Action ? GroundActionForButton?.Invoke(actionId) ?? 0 : 0;
            if (groundAction != 0)
            {
                if (outOptAreaTargeted != null)
                    *outOptAreaTargeted = false;
                var placementActor = groundAction == 7439 ? _player() : Svc.Targets.Target as IBattleChara;
                if (placementActor is not { IsDead: false } target)
                    return false;

                var location = target.Position;
                return self->UseActionLocation(actionType, groundAction,
                    NoTarget, &location, extraParam, 0);
            }

            var card = actionType == ActionType.Action ? _cardForButton(actionId) : 0;
            if (AstrologianCardTarget.IsCard(card))
            {
                var recipient = FindCardTarget(self, card);
                if (recipient == 0)
                {
                    // The party may have changed since the button was drawn.
                    if (outOptAreaTargeted != null)
                        *outOptAreaTargeted = false;
                    return false;
                }
                // Pass one original action request with the resolved card and its target.
                // Do not switch the player's selected target or send another press.
                actionId = card;
                targetId = recipient;
            }
            else if (_enabled()
                && actionType == ActionType.Action
                && actionId == AetherialManipulation
                && !IsPartyMember(targetId))
            {
                var tank = FindTank();
                if (tank != 0)
                {
                    _redirected++;
                    targetId = tank;
                }
            }
        }
        catch (Exception ex)
        {
            // Fall through with the target the player actually had.
            _log.Error(ex, "One Two Punch: party targeting failed, leaving the press alone");
        }

        var previous = _pressedAction;
        _pressedAction = actionType == ActionType.Action ? actionId : 0;
        try
        {
            return _hook!.Original(self, actionType, actionId, targetId, extraParam, mode, comboRouteId, outOptAreaTargeted);
        }
        finally
        {
            _pressedAction = previous;
        }
    }

    /// <summary>Whether the press already has somebody worth jumping to.</summary>
    private bool IsPartyMember(ulong targetId)
    {
        if (targetId is 0 or NoTarget)
            return false;

        for (var i = 0; i < _party.Length; i++)
        {
            if (_party[i]?.GameObject?.GameObjectId == targetId)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The first tank in the party list, which is the party's own ordering rather than ours -
    /// in a full party that is the main tank. Zero when there is no party, or no tank in it,
    /// in which case the press is left exactly as the player made it.
    /// </summary>
    private ulong FindTank()
    {
        for (var i = 0; i < _party.Length; i++)
        {
            var member = _party[i];
            if (member?.GameObject is null)
                continue;

            if (member.ClassJob.Value.Role != TankRole)
                continue;

            return member.GameObject.GameObjectId;
        }

        return 0;
    }

    private ulong FindCardTarget(ActionManager* manager, uint card)
    {
        var player = _player();
        if (player is null || player.Address == 0)
            return 0;

        Span<CardRecipient> candidates = stackalloc CardRecipient[_party.Length + 1];
        var count = 0;
        for (var i = 0; i <= _party.Length; i++)
        {
            // Include self even when solo. A player may also appear in the party list.
            var candidate = i == _party.Length ? player : _party[i]?.GameObject as IBattleChara;
            if (candidate is null || candidate.IsDead || !candidate.IsTargetable
                || candidate.Address == 0 || candidate.CurrentHp == 0)
                continue;
            var isSelf = candidate.GameObjectId == player.GameObjectId;
            if (!isSelf && ActionManager.GetActionInRangeOrLoS(card,
                (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)player.Address,
                (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)candidate.Address) != 0)
                continue;
            if (manager->GetActionStatus(ActionType.Action, card, candidate.GameObjectId) != 0)
                continue;

            candidates[count++] = new CardRecipient(candidate.GameObjectId, candidate.ClassJob.Value.Role,
                isSelf, candidate.CurrentHp / (float)Math.Max(1u, candidate.MaxHp));
        }

        return AstrologianCardTarget.Choose(card, candidates[..count]);
    }

    public void Dispose()
    {
        try
        {
            _hook?.Disable();
            _hook?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Error(ex, "One Two Punch: party targeting hook disposal failed.");
        }

        _hook = null;
    }
}
