using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using HarmonyLib;
using Last.Battle;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Unarmed FFI characters punch with FFI's own fist, not FFV's gray glove. Switch [Battle] FfiFist = On | Off
// (default On, user request 2026-12-10). FFV's cast and FFV's rows / assets are untouched:
//   - FFV: an empty hand is "weapon 1" (bare hand) -> battle_equipment_asset 70 = wp_ff5_pu00_c00 (8x8 glove);
//     each battle character has a right and a left weapon view (BattleWeapon.Init(weaponId)).
//   - Added: weapon 1001 (= FFV's weapon 1, other picture) -> battle_equipment_asset 1060 = wp_ff1_pu00_c00,
//     FFI's skin-tone fist (16x16, from ff1-cache via the extractor; FFI's own row is 60 -> 1000 + 60).
//   - BattleWeapon.Init(1) of a view owned by an FFI character (BattlePlayerEntity.characterStatusId in the
//     new characters' block) becomes Init(1001). Only the picture changes: damage uses the equipped item.
//   - Placement: FFV places type-3 (fist) pictures by equipment_asset_posture rows shared by every fist. FFI's
//     rows put its fist 5 px further forward and 4 px higher (FFI 5,8 / 1,8 vs FFV 0,4 / -4,4), so that offset
//     is built into the sprite's pivot instead of changing FFV's rows.
//   - Both hits (FFV punches with both empty hands) show the right-hand punch pose: CacheSprites gives FFI's
//     empty LeftAttack frames the RightAttack ones (user decision 2026-12-10: keep FFV's two hits).
internal static class UnarmedFist
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode == null || Mode.Value == "On";

    internal const int BareHand = 1, FfiBareHand = 1001, FfiAsset = 1060;
    private const string Template = "wp_ff5_pu00";   // FFV's fist groups (_c00, _c01) whose poses we mirror
    private const string Group = "wp_ff1_pu00";
    private static readonly Vector2 Shift = new(5, 4);   // FFI posture - FFV posture, pixels
    // FFV's weapon row 1 (bare hand) and FFI's fist asset row; ids replaced below
    private const string WeaponRow = "1,101,2,43,0,0,1,1,3,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,8,0,0,70,288,0,0,0,0,None";
    private const int WeaponAssetCol = 34;   // battle_equipment_asset_id
    private static bool _rows, _sprites;
    private static readonly HashSet<int> Logged = new();

    internal static void Bind(ConfigFile cfg)
    {
        Mode = cfg.Bind("Battle", "FfiFist", "On",
            new ConfigDescription("On = unarmed FFI characters punch with FFI's skin-tone fist (FFV's cast keeps FFV's glove). Off = FFV's glove for everyone.",
                new AcceptableValueList<string>("On", "Off")));
        if (!On) return;
        try
        {
            var h = new Harmony(Plugin.Guid + ".fist");
            h.Patch(AccessTools.Method(typeof(BattleWeapon), nameof(BattleWeapon.Init), new[] { typeof(int) }),
                prefix: new HarmonyMethod(typeof(UnarmedFist), nameof(InitPrefix)));
        }
        catch (Exception e) { Plugin.L.LogError("[FIST] patch failed: " + e); }
    }

    // Rows + sprites; safe to call more than once (needs master data and the asset path table).
    internal static bool Ensure()
    {
        if (!On) return false;
        try
        {
            if (!_rows)
            {
                var mm = MasterManager.Instance;
                var wl = mm.GetList<Weapon>();
                var al = mm.GetList<BattleEquipmentAsset>();
                if (!al.ContainsKey(FfiAsset)) al.Add(FfiAsset, new BattleEquipmentAsset($"{FfiAsset},{Group}_c00,3,2,0"));
                if (!wl.ContainsKey(FfiBareHand))
                {
                    var p = WeaponRow.Split(',');
                    p[0] = FfiBareHand.ToString();
                    p[WeaponAssetCol] = FfiAsset.ToString();
                    wl.Add(FfiBareHand, new Weapon(string.Join(",", p)));
                }
                _rows = true;
            }
            if (!_sprites) _sprites = Register();
            return _rows && _sprites;
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[FIST] setup failed: " + e);
            return false;
        }
    }

    // wp_ff1_pu00_c00 / _c01 from ff1-cache, at FFV's weapon-sprite addresses, same poses as FFV's fist groups.
    private static bool Register()
    {
        var rm = ResourceManager.Instance;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance;
        if (rm?.completeAssetDic == null || pm?.originalData == null) return false;
        int n = 0;
        foreach (var v in new[] { "_c00", "_c01" })
        {
            string src = Template + v, dst = Group + v;
            var dir = Path.Combine(CacheSprites.CacheRoot, "chara", "ff1", dst);
            if (!Directory.Exists(dir)) { Plugin.L.LogWarning($"[FIST] missing {dir} (run the extractor)"); return false; }
            if (pm.originalData.ContainsKey(dst) || !pm.originalData.ContainsKey(src)) continue;
            var paths = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            foreach (var kv in pm.originalData[src])
            {
                string pose = kv.Key;
                var png = Path.Combine(dir, pose + ".png");
                if (!File.Exists(png)) png = Path.Combine(dir, "Default_00.png");
                var size = TexSize(png);
                var pivot = new Vector2(0.5f - Shift.x / size.x, 0.5f - Shift.y / size.y);
                var sprite = CacheSprites.LoadPng(png, pose, pivot);
                if (sprite == null) continue;
                string address = $"Assets/GameAssets/Serial/Res/Battle/BattleWeapon/WP_FF1_Pu00{v.ToUpperInvariant()}/{pose}";
                if (!rm.completeAssetDic.ContainsKey(address)) rm.completeAssetDic.Add(address, sprite);
                paths.Add(pose, address);
                n++;
            }
            pm.originalData.Add(dst, paths);
        }
        Plugin.L.LogInfo($"[FIST] weapon {FfiBareHand} -> asset {FfiAsset} ({Group}_c00); {n} sprites registered");
        return true;
    }

    private static Vector2 TexSize(string png)
    {
        // PNG header: width / height big-endian at bytes 16..23
        var b = new byte[24];
        using (var f = File.OpenRead(png)) f.Read(b, 0, 24);
        return new Vector2((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
    }

    private static bool IsFfiCharacter(int status) =>
        NewCharacters.On && status >= NewCharacters.FirstStatus && status <= NewCharacters.LastStatus;

    private static int OwnerStatus(BattleWeapon w)
    {
        var e = w.GetComponentInParent<BattlePlayerEntity>();
        if (e != null) return e.characterStatusId;
        foreach (var x in UnityEngine.Object.FindObjectsOfType<BattlePlayerEntity>())
            if (x != null && ((x.battleWeaponRight != null && x.battleWeaponRight.Pointer == w.Pointer) ||
                              (x.battleWeaponLeft != null && x.battleWeaponLeft.Pointer == w.Pointer)))
                return x.characterStatusId;
        return 0;
    }

    private static void InitPrefix(BattleWeapon __instance, ref int weaponId)
    {
        if (weaponId != BareHand) return;
        try
        {
            int status = OwnerStatus(__instance);
            if (!IsFfiCharacter(status) || !Ensure()) return;
            weaponId = FfiBareHand;
            if (Logged.Add(status)) Plugin.L.LogInfo($"[FIST] status {status}: bare hand shown as FFI's fist (weapon {FfiBareHand})");
        }
        catch (Exception e) { Plugin.L.LogError("[FIST] " + e.Message); }
    }
}
