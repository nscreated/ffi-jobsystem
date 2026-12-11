using System;
using System.Collections.Generic;
using System.IO;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI's battle backgrounds (GameContext). FFI's parties carry their terrain's background, as FFV's do; the monster
// generator writes 1000 + FFI's background id into our parties, and this class makes those ids real:
//   ff1-cache/battlebg/bg_ff1_NN.bundle   FFI's own background bundles (copied as is by the extractor); the same
//                                          layout as FFV's bg_ff5_NN (a sprite, its texture and BgPrefab) and the
//                                          same one dependency (the shader bundle FFV already has)
//   -> path group bg_ff1_NN, built like FFV's bg_ff5_01 group with FF5_01 -> FF1_NN in keys and addresses;
//      the assets go into ResourceManager.completeAssetDic, so FFV's own loader finds them (as FfiMonsters)
//   -> battle_background_asset rows 1000 + NN -> bg_ff1_NN (Geomancy's terrain group: FFV's row 1, grassland)
// Not FFI, or the bundles missing: PartyRow puts FFV's background 1 back into the party rows.
internal static class FfiBattleBg
{
    internal const int IdBase = 1000;
    private const string FfvTemplate = "bg_ff5_01";
    private static string Dir => Path.Combine(CacheSprites.CacheRoot, "battlebg");
    private static bool Wanted => GameContext.Ffi && Directory.Exists(Dir) && Directory.GetFiles(Dir, "bg_ff1_*.bundle").Length > 0;

    private static void L(string s) => Plugin.L.LogInfo("[BATTLEBG] " + s);

    // monster_party row: background is column 1
    internal static string PartyRow(string line)
    {
        if (Wanted) return line;
        var p = line.Split(',');
        if (p.Length > 1 && int.TryParse(p[1], out int bg) && bg > IdBase) { p[1] = "1"; return string.Join(",", p); }
        return line;
    }

    private static bool _done, _failed;
    private static readonly List<AssetBundle> _bundles = new();
    private static readonly Dictionary<string, UnityEngine.Object> _assets = new();

    // Call until it returns true (managers and master data ready).
    internal static bool Ensure()
    {
        if (_failed) return true;
        if (_done) { Keep(); return true; }
        if (!Wanted) { _failed = true; return true; }
        var rm = ResourceManager.Instance;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
        var rows = MasterManager.Instance?.GetList<BattleBackgroundAsset>();
        if (rm?.completeAssetDic == null || pm == null || rows == null || rows.Count == 0) return false;
        _done = true;
        try
        {
            if (!pm.ContainsKey(FfvTemplate)) { L($"path table has no {FfvTemplate}; FFV's backgrounds stay"); _failed = true; return true; }
            var template = pm[FfvTemplate];
            int groups = 0, assets = 0;
            foreach (var f in Directory.GetFiles(Dir, "bg_ff1_*.bundle"))
            {
                string name = Path.GetFileNameWithoutExtension(f);                 // bg_ff1_NN
                if (!int.TryParse(name.Substring(7), out int nn)) continue;
                var b = AssetBundle.LoadFromFile(f);
                if (b == null) { L($"could not open {f}"); continue; }
                _bundles.Add(b);
                var names = b.GetAllAssetNames();
                string from = "FF5_01", to = $"FF1_{nn:00}";
                var group = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
                foreach (var kv in template)
                {
                    string key = kv.Key.Replace(from, to).Replace(from.ToLowerInvariant(), to.ToLowerInvariant());
                    string address = kv.Value.Replace(from, to);
                    group[key] = address;
                    string lower = address.ToLowerInvariant();
                    string full = null;
                    foreach (var n in names)
                        if (n.ToLowerInvariant() == lower || n.ToLowerInvariant().StartsWith(lower + ".")) { full = n; break; }
                    if (full == null) { if (groups == 0) L($"{name}: no asset for {address}"); continue; }
                    // a .png holds a Texture2D and a Sprite: take what FFV's own entry is (the sprite when asked)
                    var type = full.EndsWith(".prefab") ? Il2CppInterop.Runtime.Il2CppType.Of<GameObject>() : Il2CppInterop.Runtime.Il2CppType.Of<Sprite>();
                    var obj = b.LoadAsset(full, type) ?? b.LoadAsset(full, Il2CppInterop.Runtime.Il2CppType.Of<UnityEngine.Object>());
                    if (obj == null) continue;
                    obj.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    _assets[address] = obj;
                    assets++;
                }
                if (!pm.ContainsKey(name)) pm.Add(name, group);
                int id = IdBase + nn;
                if (!rows.ContainsKey(id)) rows.Add(id, new BattleBackgroundAsset($"{id},{name},{rows[1].AbilityRandomGroupId}"));
                groups++;
            }
            if (groups > 0)
            {
                string sample = "";
                foreach (var kv in template) sample += $" {kv.Key}={kv.Value}";
                L($"{groups} FFI backgrounds ({assets} assets) as rows {IdBase + 1}+; FFV's template group:{sample}");
            }
            Keep();
        }
        catch (Exception e) { Plugin.L.LogError("[BATTLEBG] " + e); _failed = true; }
        return true;
    }

    private static void Keep()
    {
        var d = ResourceManager.Instance?.completeAssetDic;
        if (d == null) return;
        foreach (var kv in _assets)
        {
            if (d.ContainsKey(kv.Key))
            {
                if (d[kv.Key] != null && d[kv.Key].Pointer == kv.Value.Pointer) continue;
                d.Remove(kv.Key);
            }
            d.Add(kv.Key, kv.Value);
        }
    }
}
