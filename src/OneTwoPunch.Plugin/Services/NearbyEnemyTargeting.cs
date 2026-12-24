using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using OneTwoPunch.Core.Jobs.Dancer;
using OneTwoPunch.Core.Jobs.Samurai;

namespace OneTwoPunch.Plugin.Services;

public static unsafe class NearbyEnemyTargeting
{
    public static ulong FindNearby(uint actionId, IObjectTable objects, IGameObject? selected)
    {
        if (!DancerEnemyTarget.IsTargetedDamage(actionId) && !SamuraiEnemyTarget.IsTargetedDamage(actionId))
            return 0;
        if (objects.LocalPlayer is not { } player)
            return 0;
        var manager = ActionManager.Instance();
        if (manager is null)
            return 0;
        // A selected enemy always wins, even if the player deliberately chose one farther away.
        if (selected is IBattleNpc { IsDead: false, IsTargetable: true, CurrentHp: > 0 } chosen
            && (chosen.StatusFlags & StatusFlags.Hostile) != 0)
            return 0;

        var candidates = new List<DancerEnemyCandidate>();
        foreach (var obj in objects)
        {
            if (obj is not IBattleNpc npc || npc.BattleNpcKind != BattleNpcSubKind.Combatant)
                continue;
            var distance = Math.Max(0, Vector3.Distance(player.Position, npc.Position) - npc.HitboxRadius);
            if (!npc.IsTargetable || npc.IsDead || npc.CurrentHp == 0
                || (npc.StatusFlags & StatusFlags.Hostile) == 0 || !float.IsFinite(distance) || distance > DancerEnemyTarget.Radius)
                continue;
            // A nearer enemy behind an obstacle must not hide another usable one.
            // This is only a readiness query; the normal action call enforces recasts.
            if (manager->GetActionStatus(ActionType.Action, actionId, npc.GameObjectId,
                    checkRecastActive: false, checkCastingActive: false) != 0)
                continue;
            candidates.Add(new(npc.GameObjectId, distance, true, true, false));
        }
        return DancerEnemyTarget.Choose(candidates.ToArray());
    }
}
