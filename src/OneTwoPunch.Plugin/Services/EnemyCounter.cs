using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using OneTwoPunch.Core.Jobs.Healers;

namespace OneTwoPunch.Plugin.Services;

/// <summary>
/// Counts how many enemies the job's AoE would actually hit, so the AoE button can fall
/// back to single target on a lone boss instead of quietly losing damage.
/// </summary>
public static class EnemyCounter
{
    public static int CountAround(
        IObjectTable objects,
        IGameObject? target,
        float radius,
        bool includeHitboxRadius,
        IBattleNpc? pneumaTarget,
        out bool pneumaHitsAnotherEnemy)
    {
        pneumaHitsAnotherEnemy = false;
        if (target is null)
            return 0;

        var count = 0;
        var aim = pneumaTarget is null ? default : pneumaTarget.Position - target.Position;

        foreach (var obj in objects)
        {
            if (obj.ObjectKind != ObjectKind.BattleNpc)
                continue;

            if (obj is not IBattleNpc npc)
                continue;

            if (!npc.IsTargetable || npc.IsDead || npc.CurrentHp == 0)
                continue;

            // Combatant is the sub-kind for actual enemies. Without this a pet or a
            // friendly battle NPC standing nearby would flip the button to AoE.
            if (npc.BattleNpcKind != BattleNpcSubKind.Combatant)
                continue;

            if (!includeHitboxRadius && (npc.StatusFlags & StatusFlags.Hostile) == 0)
                continue;

            var dx = npc.Position.X - target.Position.X;
            var dy = includeHitboxRadius ? 0 : npc.Position.Y - target.Position.Y;
            var dz = npc.Position.Z - target.Position.Z;
            var reach = radius + (includeHitboxRadius ? npc.HitboxRadius : 0);

            if ((dx * dx) + (dy * dy) + (dz * dz) > reach * reach)
                continue;

            count++;
            if (pneumaTarget is not null && !pneumaHitsAnotherEnemy
                && npc.GameObjectId != pneumaTarget.GameObjectId && (npc.StatusFlags & StatusFlags.Hostile) != 0)
                pneumaHitsAnotherEnemy = SageRotation.InPneumaLine(new(aim.X, aim.Z), new(dx, dz), npc.HitboxRadius);
        }

        return count;
    }
}
