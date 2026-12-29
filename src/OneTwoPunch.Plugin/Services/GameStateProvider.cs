using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Samurai;
using OneTwoPunch.Core.Model;

namespace OneTwoPunch.Plugin.Services;

/// <summary>
/// Turns the live game into a <see cref="CombatSnapshot"/>. This is the only place in the
/// plugin that knows about both Dalamud and the rotation engine, which is what keeps the
/// engine testable without the game.
/// </summary>
public sealed unsafe class GameStateProvider(
    ICondition condition,
    ITargetManager targets,
    IObjectTable objects,
    IJobGauges gauges,
    MovementTracker movement,
    PotionTracker potions,
    Configuration config)
{
    private readonly CombatSnapshot _snapshot = new();
    /// <summary>How often the object table is swept to count enemies.</summary>
    private const double EnemyCountInterval = 0.2;

    private readonly List<StatusEntry> _self = [];
    private readonly List<StatusEntry> _target = [];

    private float _combatDuration;
    private bool _wasInCombat;

    // Enemy counting walks the whole object table. Even at once per frame that is a lot of
    // work for a number that changes on the timescale of a pull, not a frame.
    private int _enemyCount;
    private double _enemyCountedAt = double.NegativeInfinity;
    private ulong _enemyCountCenter;
    private uint _enemyCountJob;
    private ulong _pneumaTargetId;
    private bool _pneumaHitsAnotherEnemy;

    private double _rangeCheckedAt;
    private float _outOfRangeFor;
    private ulong _rangeTarget;

    public void Tick(float deltaSeconds)
    {
        var inCombat = condition[ConditionFlag.InCombat];

        if (inCombat && !_wasInCombat)
            _combatDuration = 0f;
        else if (inCombat)
            _combatDuration += deltaSeconds;
        else
            _combatDuration = 0f;

        _wasInCombat = inCombat;
    }

    public CombatSnapshot? Build(IJobRotation? job, double now)
    {
        var player = objects.LocalPlayer;
        if (player is null)
            return null;

        var s = _snapshot;
        s.JobId = player.ClassJob.RowId;
        s.Level = player.Level;
        s.Mp = player.CurrentMp;
        s.MaxMp = player.MaxMp;
        s.PlayerHpFraction = player.MaxHp > 0 ? player.CurrentHp / (float)player.MaxHp : 1f;
        s.InCombat = condition[ConditionFlag.InCombat];
        s.IsCasting = player.IsCasting;
        s.CombatDuration = _combatDuration;
        s.Now = now;

        s.IsMoving = movement.IsMoving;
        s.MovingFor = movement.MovingFor;
        s.StillFor = movement.StillFor;

        if (job is not null)
        {
            FillGcd(s, job);
            FillGauges(s, job);
            FillPotion(s);
        }
        else
        {
            s.GcdRemaining = 0;
        }
        FillTarget(s, job, player);
        FillStatuses(s, player);
        FillCombo(s);

        return s;
    }

    private void FillGcd(CombatSnapshot s, IJobRotation job)
    {
        var manager = ActionManager.Instance();
        if (manager is null)
            return;

        // Read the GCD off the job's own basic weaponskill, so it reflects the player's
        // actual skill/spell speed rather than an assumed 2.5s.
        var probe = job.GcdProbe.Id;
        var total = manager->GetRecastTime(ActionType.Action, probe);
        var elapsed = manager->GetRecastTimeElapsed(ActionType.Action, probe);

        s.GcdTotal = total > 0f ? total : 2.5f;

        // Elapsed is zero when the recast is not running at all, which means the global is
        // ready now - not a full global away. Subtracting gave a whole GCD of imaginary
        // weave room at exactly the moment the answer should have been "press the global".
        s.GcdRemaining = elapsed <= 0f ? 0f : Math.Max(0f, total - elapsed);

        // The probe only speaks for its own recast, and the global is not always that long.
        // Cast one of Pictomancer's motifs and the global runs for four seconds, but the
        // basic weaponskill still answers two and a half - so from two and a half seconds on
        // the plugin believed the global was up while the game had another second and a half
        // to go, and spent it offering weaves that would not fit and a global that could not
        // be pressed. The group's own timer is the whole truth, including whose recast set it.
        var group = manager->GetRecastGroup((int)ActionType.Action, probe);
        if (group >= 0)
        {
            var detail = manager->GetRecastGroupDetail(group);
            if (detail is not null)
            {
                if (detail->IsActive)
                {
                    if (detail->Total > 0f)
                        s.GcdTotal = detail->Total;

                    s.GcdRemaining = Math.Max(0f, detail->Total - detail->Elapsed);
                }
                else
                {
                    s.GcdRemaining = 0f;
                }
            }
        }
        s.AnimationLock = Math.Max(0f, manager->AnimationLock);
    }

    private void FillTarget(CombatSnapshot s, IJobRotation? job, IPlayerCharacter player)
    {
        var target = targets.Target;
        var battleTarget = target as IBattleChara;

        s.TargetId = battleTarget?.GameObjectId ?? CombatSnapshot.NoTarget;
        s.HasTarget = battleTarget is not null;
        s.TargetIsDead = battleTarget?.IsDead == true;
        s.TargetIsHostile = battleTarget is IBattleNpc
            || Plugin.ClientState.IsPvP && battleTarget is IPlayerCharacter opponent
                && (opponent.StatusFlags & StatusFlags.Hostile) != 0;
        s.TargetDistance = battleTarget is null ? float.PositiveInfinity
            : Math.Max(0, System.Numerics.Vector3.Distance(player.Position, battleTarget.Position)
                - battleTarget.HitboxRadius);

        // Both addresses are handed straight to the game as pointers. A target that was
        // destroyed between frames leaves a live-looking wrapper around a null address, and
        // dereferencing that in native code takes the whole process down - so they are
        // checked here rather than trusted.
        var playerAddress = player.Address;
        var targetAddress = battleTarget?.Address ?? nint.Zero;

        var rangeProbe = job is SamuraiRotation && s.Level >= SamuraiActions.Gyofu.Level
            ? SamuraiActions.Gyofu.Id : job?.GcdProbe.Id ?? 0;
        s.TargetInRange = rangeProbe != 0 && playerAddress != nint.Zero
            && targetAddress != nint.Zero
            && ActionManager.GetActionInRangeOrLoS(
                rangeProbe,
                (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)playerAddress,
                (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)targetAddress) == 0;

        // Accumulated rather than read fresh, so the rules can ride out a blip. Reset the
        // moment reach comes back, so a genuine walk away still counts from when it started.
        var sinceLastCheck = _rangeCheckedAt > 0d ? (float)(s.Now - _rangeCheckedAt) : 0f;
        _rangeCheckedAt = s.Now;
        // Losing a target or being in melee must not accumulate a ranged
        // window to be spent on the next enemy during a target swap.
        var resetReach = job is SamuraiRotation && (_rangeTarget != s.TargetId || !s.TargetIsHostile
            || s.TargetIsDead || s.TargetDistance <= SamuraiRotation.MeleeReach);
        _rangeTarget = s.TargetId;
        _outOfRangeFor = s.TargetInRange || resetReach ? 0f : _outOfRangeFor + Math.Max(0f, sinceLastCheck);
        s.OutOfRangeFor = _outOfRangeFor;

        s.TargetHpFraction = battleTarget is { MaxHp: > 0 }
            ? (float)battleTarget.CurrentHp / battleTarget.MaxHp
            : 1f;

        // Nothing hostile and targetable means the boss is away: hold burst.
        s.InDowntime = battleTarget is null || !battleTarget.IsTargetable;

        var center = job?.AoeCenteredOnPlayer == true ? player : battleTarget;
        var centerId = center?.GameObjectId ?? CombatSnapshot.NoTarget;
        var pneumaTarget = job?.JobId == 40 && config.SageAoePneuma && s.InCombat
            && s.Level >= 90 && s.TargetDistance <= job.AoeRadius ? battleTarget as IBattleNpc : null;
        var pneumaId = pneumaTarget?.GameObjectId ?? 0;
        if (job is not null && (s.Now - _enemyCountedAt >= EnemyCountInterval
            || !job.AoeIncludesHitboxRadius
            || centerId != _enemyCountCenter || job.JobId != _enemyCountJob || pneumaId != _pneumaTargetId))
        {
            _pneumaHitsAnotherEnemy = false;
            _enemyCount = !job.AoeCenteredOnPlayer && !s.TargetIsHostile ? 0
                : EnemyCounter.CountAround(objects, center, job.AoeRadius, job.AoeIncludesHitboxRadius,
                    pneumaTarget, out _pneumaHitsAnotherEnemy);
            _pneumaTargetId = pneumaId;
            _enemyCountedAt = s.Now;
            _enemyCountCenter = centerId;
            _enemyCountJob = job.JobId;
        }

        s.EnemiesInAoeRange = job is null ? 0 : _enemyCount;
        s.PneumaHitsAnotherEnemy = pneumaTarget is not null && _pneumaHitsAnotherEnemy;

        s.Position = config.DetectPositionals && battleTarget is not null
            ? PositionMath.Relative(player, battleTarget)
            : RelativePosition.Unknown;
    }

    private void FillPotion(CombatSnapshot s)
    {
        if (!config.PotionEnabled || config.PotionItemId == 0)
        {
            s.PotionAvailable = false;
            s.PotionCooldownRemaining = float.MaxValue;
            return;
        }

        var remaining = potions.CooldownRemaining(config.PotionItemId, config.PotionPreferHq);
        s.PotionCooldownRemaining = remaining;
        s.PotionAvailable = remaining <= 0f;
    }

    private void FillStatuses(CombatSnapshot s, IPlayerCharacter player)
    {
        _self.Clear();
        foreach (var status in player.StatusList)
        {
            if (status.StatusId == 0)
                continue;

            _self.Add(new StatusEntry(
                status.StatusId,
                status.RemainingTime < 0f ? float.PositiveInfinity : status.RemainingTime,
                (byte)status.Param));
        }

        _target.Clear();
        s.TargetHasPendingRaise = false;
        if (targets.Target is IBattleChara battleTarget)
        {
            foreach (var status in battleTarget.StatusList)
            {
                if (status.StatusId == 0)
                    continue;

                // Another healer's pending raise matters even though their DoTs do not.
                if (status.StatusId == 148)
                    s.TargetHasPendingRaise = true;

                // Only our own debuffs. Another Dragoon's dot must never suppress ours.
                if (status.SourceId != player.EntityId)
                    continue;

                _target.Add(new StatusEntry(
                    status.StatusId,
                    status.RemainingTime < 0f ? float.PositiveInfinity : status.RemainingTime,
                    (byte)status.Param));
            }
        }

        s.SelfStatuses = _self;
        s.TargetStatuses = _target;
    }

    private static void FillCombo(CombatSnapshot s)
    {
        var manager = ActionManager.Instance();
        if (manager is null)
            return;

        s.ComboTimeRemaining = Math.Max(0f, manager->Combo.Timer);
        s.LastComboAction = s.ComboTimeRemaining > 0f ? manager->Combo.Action : 0u;
    }

    /// <summary>
    /// Maps the live job gauge onto the engine's plain structs. Member names here were read
    /// off the Dalamud build in CI rather than guessed - see the "Probe Dalamud API surface"
    /// step in .github/workflows/ci.yml.
    /// </summary>
    private void FillGauges(CombatSnapshot s, IJobRotation job)
    {
        switch (job.JobId)
        {
            case 19:
            {
                s.Gauges.Paladin.Oath = gauges.Get<PLDGauge>().OathGauge;
                break;
            }

            case 21:
            {
                s.Gauges.Warrior.BeastGauge = gauges.Get<WARGauge>().BeastGauge;
                break;
            }

            case 32:
            {
                var g = gauges.Get<DRKGauge>();
                ref var t = ref s.Gauges.DarkKnight;
                t.Blood = g.Blood;
                t.DarksideTimeRemaining = g.DarksideTimeRemaining / 1000f;
                t.ShadowTimeRemaining = g.ShadowTimeRemaining / 1000f;
                t.HasDarkArts = g.HasDarkArts;
                t.DeliriumStep = (byte)g.DeliriumComboStep;
                break;
            }

            case 37:
            {
                var g = gauges.Get<GNBGauge>();
                ref var t = ref s.Gauges.Gunbreaker;
                t.Ammo = g.Ammo;
                t.AmmoComboStep = g.AmmoComboStep;
                break;
            }

            case 20:
            {
                var g = gauges.Get<MNKGauge>();
                ref var t = ref s.Gauges.Monk;
                t.Chakra = g.Chakra;
                t.BlitzTimeRemaining = g.BlitzTimeRemaining / 1000f;
                t.OpoOpoFury = g.OpoOpoFury;
                t.RaptorFury = g.RaptorFury;
                t.CoeurlFury = g.CoeurlFury;
                t.NadiFlags = (byte)g.Nadi;

                // The snapshot is one object reused every frame, so these have to be cleared
                // before they are filled. Left to latch, the first Blitz of a pull turns all
                // three on for good and Perfect Balance never asks for anything but Opo-opo
                // again - which is exactly what a recorded pull did: five Blitzes, one
                // Phantom Rush, and the two Solar windows both coming out Lunar.
                t.HasOpoChakra = false;
                t.HasRaptorChakra = false;
                t.HasCoeurlChakra = false;

                // Compared as raw values so the engine needs no Dalamud enum.
                var opened = 0;
                var first = 0;
                var matching = true;
                foreach (var chakra in g.BeastChakra)
                {
                    var value = (int)chakra;
                    if (value == 0)
                        continue;

                    if (opened == 0)
                        first = value;
                    else if (value != first)
                        matching = false;

                    // 1 Opo-opo, 2 Raptor, 3 Coeurl. Which ones are open is what tells the
                    // list whether it can still build a Blitz of three different chakra.
                    if (value == 1)
                        t.HasOpoChakra = true;
                    else if (value == 2)
                        t.HasRaptorChakra = true;
                    else if (value == 3)
                        t.HasCoeurlChakra = true;

                    opened++;
                }

                t.BeastChakraCount = (byte)opened;
                t.BeastChakraMatching = opened > 0 && matching;
                break;
            }

            case 22:
            {
                var g = gauges.Get<DRGGauge>();
                s.Gauges.Dragoon.FirstmindsFocus = g.FirstmindsFocusCount;
                s.Gauges.Dragoon.LotdTimeRemaining = g.LOTDTimer / 1000f;
                break;
            }

            case 23:
            {
                var g = gauges.Get<BRDGauge>();
                ref var t = ref s.Gauges.Bard;
                t.SongTimeRemaining = g.SongTimer / 1000f;
                t.Repertoire = g.Repertoire;
                t.SoulVoice = g.SoulVoice;
                t.SongId = (byte)g.Song;

                var coda = 0;
                foreach (var song in g.Coda)
                {
                    if ((int)song != 0)
                        coda++;
                }

                t.CodaCount = (byte)coda;
                break;
            }

            case 25:
            {
                var g = gauges.Get<BLMGauge>();
                ref var t = ref s.Gauges.BlackMage;
                t.AstralFire = g.AstralFireStacks;
                t.UmbralIce = g.UmbralIceStacks;
                t.UmbralHearts = g.UmbralHearts;
                t.PolyglotStacks = g.PolyglotStacks;
                t.AstralSoulStacks = (byte)Math.Clamp(g.AstralSoulStacks, 0, 255);
                t.EnochianTimeRemaining = g.EnochianTimer / 1000f;
                t.ParadoxActive = g.IsParadoxActive;
                break;
            }

            case 24:
                s.Gauges.WhiteMageBloodLily = gauges.Get<WHMGauge>().BloodLily;
                break;
            case 28:
            {
                var g = gauges.Get<SCHGauge>();
                ref var t = ref s.Gauges.Scholar;
                t.Aetherflow = g.Aetherflow;
                t.FairyGauge = g.FairyGauge;
                t.SeraphActive = g.SeraphTimer > 0;
                break;
            }
            case 40:
            {
                var g = gauges.Get<SGEGauge>();
                ref var t = ref s.Gauges.Sage;
                t.Addersgall = g.Addersgall;
                t.Addersting = g.Addersting;
                t.Eukrasia = g.Eukrasia;
                break;
            }
            case 27:
            {
                var g = gauges.Get<SMNGauge>();
                ref var t = ref s.Gauges.Summoner;
                t.AetherflowStacks = g.AetherflowStacks;
                t.Attunement = g.AttunementCount;
                var local = objects.LocalPlayer;
                t.HasPet = false;
                if (local is not null)
                    foreach (var obj in objects)
                        if (obj is IBattleNpc { BattleNpcKind: BattleNpcSubKind.Pet, IsDead: false }
                            && (obj.OwnerId == local.EntityId || obj.OwnerId == local.GameObjectId))
                        {
                            t.HasPet = true;
                            break;
                        }
                t.SummonTimeRemaining = g.SummonTimerRemaining / 1000f;
                t.IfritReady = g.IsIfritReady;
                t.TitanReady = g.IsTitanReady;
                t.GarudaReady = g.IsGarudaReady;
                t.BahamutReady = g.IsBahamutReady;
                t.PhoenixReady = g.IsPhoenixReady;
                t.IfritAttuned = g.IsIfritAttuned;
                t.TitanAttuned = g.IsTitanAttuned;
                t.GarudaAttuned = g.IsGarudaAttuned;
                break;
            }

            case 30:
            {
                var g = gauges.Get<NINGauge>();
                s.Gauges.Ninja.Ninki = g.Ninki;
                s.Gauges.Ninja.Kazematoi = g.Kazematoi;
                break;
            }

            case 31:
            {
                var g = gauges.Get<MCHGauge>();
                ref var t = ref s.Gauges.Machinist;
                t.Heat = g.Heat;
                t.Battery = g.Battery;
                t.LastSummonBatteryPower = g.LastSummonBatteryPower;
                t.Overheated = g.IsOverheated;
                t.OverheatTimeRemaining = g.OverheatTimeRemaining / 1000f;
                t.RobotActive = g.IsRobotActive;
                t.SummonTimeRemaining = g.SummonTimeRemaining / 1000f;
                break;
            }

            case 34:
            {
                var g = gauges.Get<SAMGauge>();
                ref var t = ref s.Gauges.Samurai;
                t.Kenki = g.Kenki;
                t.Meditation = g.MeditationStacks;
                t.HasSetsu = g.HasSetsu;
                t.HasGetsu = g.HasGetsu;
                t.HasKa = g.HasKa;
                break;
            }

            case 35:
            {
                var g = gauges.Get<RDMGauge>();
                s.Gauges.RedMage.WhiteMana = g.WhiteMana;
                s.Gauges.RedMage.BlackMana = g.BlackMana;
                s.Gauges.RedMage.ManaStacks = g.ManaStacks;
                break;
            }

            case 38:
            {
                var g = gauges.Get<DNCGauge>();
                ref var t = ref s.Gauges.Dancer;
                t.Feathers = g.Feathers;
                t.Esprit = g.Esprit;
                t.CompletedSteps = g.CompletedSteps;
                t.Dancing = g.IsDancing;
                t.NextStep = g.NextStep;
                break;
            }

            case 39:
            {
                var g = gauges.Get<RPRGauge>();
                ref var t = ref s.Gauges.Reaper;
                t.Soul = g.Soul;
                t.Shroud = g.Shroud;
                t.EnshroudTimeRemaining = g.EnshroudedTimeRemaining / 1000f;
                t.LemureShroud = g.LemureShroud;
                t.VoidShroud = g.VoidShroud;
                break;
            }

            case 41:
            {
                var g = gauges.Get<VPRGauge>();
                ref var t = ref s.Gauges.Viper;
                t.RattlingCoils = g.RattlingCoilStacks;
                t.SerpentOffering = g.SerpentOffering;
                t.AnguineTribute = g.AnguineTribute;
                t.DreadCombo = (DreadCombo)(byte)g.DreadCombo;
                t.SerpentCombo = (SerpentCombo)(byte)g.SerpentCombo;
                break;
            }

            case 42:
            {
                var g = gauges.Get<PCTGauge>();
                ref var t = ref s.Gauges.Pictomancer;

                // Dalamud spells this member "PalleteGauge".
                t.PaletteGauge = g.PalleteGauge;
                t.Paint = g.Paint;
                t.CreatureMotifDrawn = g.CreatureMotifDrawn;
                t.WeaponMotifDrawn = g.WeaponMotifDrawn;
                t.LandscapeMotifDrawn = g.LandscapeMotifDrawn;
                t.MooglePortraitReady = g.MooglePortraitReady;
                t.MadeenPortraitReady = g.MadeenPortraitReady;
                break;
            }
        }
    }
}
