using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using Last.Battle.Calc;

namespace FFV.FF1Mod;

/// <summary>
/// FFV keys each weapon's battle formula by weapon id outside the master rows (BattleExtraDesc weapon_prog_list, read
/// through CalcMaster.GetWeaponProg). A new weapon id has no entry, and every swing with it misses. An FFI weapon
/// (FfiItemRows.WeaponLook) takes the entry of a plain FFV weapon of its category (tools/items/gen.py W_FORMULA),
/// never its look weapon's, which may be special (Brave Blade, Sage's Staff, Rune Blade).
/// </summary>
internal static class FfiWeaponData
{
    private static readonly Dictionary<int, int> Look = new();
    private static bool _logged;

    internal static void Patch(Harmony h)
    {
        foreach (var (ours, ffv) in FfiItemRows.WeaponLook) Look[ours] = ffv;
        h.Patch(AccessTools.Method(typeof(CalcMaster), nameof(CalcMaster.GetWeaponProg)),
            postfix: new HarmonyMethod(typeof(FfiWeaponData), nameof(ProgPost)));
    }

    private static void ProgPost(CalcMaster __instance, int id, ref BattleExtraDesc.WeaponProgList __result)
    {
        try
        {
            if (__result != null || !Look.TryGetValue(id, out int ffv)) return;
            __result = __instance.GetWeaponProg(ffv);
            if (!_logged) { _logged = true; Plugin.L.LogInfo($"[ITEMS] weapon {id} uses weapon {ffv}'s battle formula ({__result?.weapon_prog})"); }
        }
        catch (Exception e) { Plugin.L.LogWarning("[ITEMS] weapon formula: " + e.Message); }
    }
}
