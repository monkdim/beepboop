namespace OneTwoPunch.Core.Jobs.Samurai;

/// <summary>Enemy-targeted damage only; movement and utility are deliberately excluded.</summary>
public static class SamuraiEnemyTarget
{
    public static bool IsTargetedDamage(uint id) =>
        id == SamuraiActions.Hakaze.Id || id == SamuraiActions.Gyofu.Id
        || id == SamuraiActions.Jinpu.Id || id == SamuraiActions.Shifu.Id
        || id == SamuraiActions.Gekko.Id || id == SamuraiActions.Kasha.Id || id == SamuraiActions.Yukikaze.Id
        || id == SamuraiActions.Fuga.Id || id == SamuraiActions.Enpi.Id
        || id == SamuraiActions.Higanbana.Id || id == SamuraiActions.MidareSetsugekka.Id
        || id == SamuraiActions.TendoSetsugekka.Id || id == SamuraiActions.KaeshiSetsugekka.Id
        || id == SamuraiActions.TendoKaeshiSetsugekka.Id || id == SamuraiActions.OgiNamikiri.Id
        || id == SamuraiActions.KaeshiNamikiri.Id || id == SamuraiActions.HissatsuShinten.Id
        || id == SamuraiActions.HissatsuGuren.Id || id == SamuraiActions.HissatsuSenei.Id
        || id == SamuraiActions.Shoha.Id || id == SamuraiActions.Zanshin.Id;
}
