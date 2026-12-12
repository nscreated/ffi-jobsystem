using System;
using HarmonyLib;
using Last.Battle;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's Fear: frightened enemies run away. Fear (7131) runs FFI's Fear function (27, value 40), which FFV's engine
/// keeps (the enemy's TemporaryFear / ConfirmedFear rises by 40 a cast) but never acts on. Here, when a frightened
/// FFI monster that is not a boss decides an act, it may flee instead: its act becomes Flee (415, the FFI monsters'
/// own flee). Chance per act: half its fear (40 = 20%, 80 = 40% ...), +20 if its level is below the party's highest,
/// at most 80%. Only when the game is FFI (GameContext).
/// </summary>
internal static class FfiFear
{
    private const int Flee = 415, MaxChance = 80, LevelBonus = 20;
    private static readonly Random _rng = new();

    internal static void Patch(Harmony h) =>
        h.Patch(AccessTools.Method(typeof(BattleStatusControlInfo), nameof(BattleStatusControlInfo.ActDecision)),
            prefix: new HarmonyMethod(typeof(FfiFear), nameof(DecisionPre)));

    private static void L(string s) => Plugin.L.LogInfo("[FEAR] " + s);

    private static void DecisionPre(BattleStatusControlInfo __instance, ref BattleActData battleActData)
    {
        try
        {
            if (!GameContext.Ffi) return;
            var enemy = battleActData?.AttackUnitData?.TryCast<BattleEnemyData>();
            var m = enemy?.MonsterMaster;
            if (m == null || m.Id <= 1000 || m.IsBoss()) return;
            var q = enemy!.BattleUnitDataInfo.Parameter;
            int fear = q.ConfirmedFear();
            if (fear <= 0) return;
            if (battleActData.abilityList != null && battleActData.abilityList.Count > 0 && battleActData.abilityList[0].Id == Flee) return;
            int top = 0;
            foreach (var p in __instance.BattlePlayerDatasList)
                if (p != null && p.BattleUnitDataInfo.Parameter.CurrentHP > 0) top = Math.Max(top, p.BattleUnitDataInfo.Parameter.ConfirmedLevel());
            int chance = Math.Min(MaxChance, fear / 2 + (q.ConfirmedLevel() < top ? LevelBonus : 0));
            bool flees = _rng.Next(100) < chance;
            L($"monster {m.Id} fear {fear}: {(flees ? "flees" : "stays")} ({chance}%)");
            if (!flees) return;
            var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<BattleUnitData>(1);
            arr[0] = battleActData.AttackUnitData;
            var act = ActUtility.CreateEnemyAiBattleActData(Flee, battleActData.AttackUnitData, arr, BattleActData.ActType.Normal);
            if (act != null) battleActData = act;
        }
        catch (Exception e) { Plugin.L.LogWarning("[FEAR] " + e.Message); }
    }
}
