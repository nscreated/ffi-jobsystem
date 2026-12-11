using System;
using BepInEx.Configuration;
using HarmonyLib;
using Last.Battle;
using UnityEngine;

namespace FFV.FF1Mod;

// Recon (unarmed punch view), switch [Recon] Weapons = Off | Log. Log only, never save:
//   W1 BattleWeapon.Init(weaponId): weapon id, the view's object path, and which BattlePlayerEntity owns it
//      (battleWeaponRight / battleWeaponLeft) with that entity's characterStatusId.
//   W2 LoadWeaponAsset.LoadAsset(weaponId) and GetPositioningByType(type) -> (pos, rotation, pivot), asset name.
//   W3 BattleWeapon.ChangeWeaponSprite(int) / AttackMotion(int).
//   W4 once: AssetBundlePathMatch entry for wp_ff5_pu00_c00 (address scheme for weapon sprites).
internal static class WeaponProbe
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode != null && Mode.Value == "Log";
    private static bool _paths;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "Weapons", "Off",
            new ConfigDescription("Log = log how battle weapon views (incl. the bare-hand fist) are created and placed. Test only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try
        {
            var h = new Harmony(Plugin.Guid + ".weaponprobe");
            void P(Type t, string name, Type[] args, string pre = null, string post = null)
            {
                var m = AccessTools.Method(t, name, args);
                if (m == null) { L($"no method {t.Name}.{name}"); return; }
                h.Patch(m, prefix: pre == null ? null : new HarmonyMethod(typeof(WeaponProbe), pre),
                           postfix: post == null ? null : new HarmonyMethod(typeof(WeaponProbe), post));
            }
            P(typeof(BattleWeapon), nameof(BattleWeapon.Init), new[] { typeof(int) }, post: nameof(InitPost));
            P(typeof(LoadWeaponAsset), nameof(LoadWeaponAsset.LoadAsset), new[] { typeof(int) }, pre: nameof(LoadPre));
            P(typeof(LoadWeaponAsset), nameof(LoadWeaponAsset.GetPositioningByType), new[] { typeof(int) }, post: nameof(PosPost));
            P(typeof(BattleWeapon), nameof(BattleWeapon.ChangeWeaponSprite), new[] { typeof(int) }, pre: nameof(SpritePre));
            P(typeof(BattleWeapon), nameof(BattleWeapon.AttackMotion), new[] { typeof(int) }, pre: nameof(MotionPre));
            L("patched");
        }
        catch (Exception e) { Plugin.L.LogError("[WPNPROBE] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[WPNPROBE] " + s);

    private static string Path(Transform t)
    {
        string p = "";
        for (int i = 0; t != null && i < 6; i++, t = t.parent) p = "/" + t.name + p;
        return p;
    }

    private static string Owner(BattleWeapon w)
    {
        try
        {
            foreach (var e in UnityEngine.Object.FindObjectsOfType<BattlePlayerEntity>())
            {
                if (e == null) continue;
                if (e.battleWeaponRight != null && e.battleWeaponRight.Pointer == w.Pointer) return $"right of status {e.characterStatusId}";
                if (e.battleWeaponLeft != null && e.battleWeaponLeft.Pointer == w.Pointer) return $"left of status {e.characterStatusId}";
            }
            var pe = w.GetComponentInParent<BattlePlayerEntity>();
            return pe != null ? $"parent entity status {pe.characterStatusId}" : "owner not found";
        }
        catch (Exception ex) { return "owner? " + ex.GetType().Name; }
    }

    private static void InitPost(BattleWeapon __instance, int weaponId)
    {
        try
        {
            L($"W1 BattleWeapon.Init({weaponId}) {Path(__instance.transform)}; {Owner(__instance)}; motion {__instance.GetMotionType()} type {__instance.GetEquipmentAssetTypeId()}");
            if (!_paths) Paths();
        }
        catch (Exception e) { L("W1 " + e.Message); }
    }

    private static void LoadPre(int weaponId) => L($"W2 LoadWeaponAsset.LoadAsset({weaponId})");

    private static void PosPost(LoadWeaponAsset __instance, int type, Il2CppSystem.ValueTuple<Vector2, int, Vector2> __result)
    {
        try { L($"W2 GetPositioningByType({type}) asset {__instance.GetAssetName(0)} -> pos {__result.Item1} rot {__result.Item2} pivot {__result.Item3}"); }
        catch (Exception e) { L("W2 " + e.Message); }
    }

    private static void SpritePre(BattleWeapon __instance, int spriteNumber) => L($"W3 ChangeWeaponSprite({spriteNumber}) {Owner(__instance)}");
    private static void MotionPre(BattleWeapon __instance, int shakeTypeId) => L($"W3 AttackMotion({shakeTypeId}) {Owner(__instance)}");

    private static void Paths()
    {
        _paths = true;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance;
        if (pm?.originalData == null) { L("W4 no path table"); return; }
        foreach (var g in new[] { "wp_ff5_pu00_c00", "wp_ff5_pu00_c01", "wp_ff1_ma00_c00" })
        {
            if (!pm.originalData.ContainsKey(g)) { L($"W4 {g}: not in path table"); continue; }
            foreach (var kv in pm.originalData[g]) L($"W4 {g}: {kv.Key} -> {kv.Value}");
        }
    }
}
