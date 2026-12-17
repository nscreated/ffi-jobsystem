using System;
using System.Collections.Generic;
using System.IO;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI's field sprites (people, objects, event characters, vehicles) for FFI's maps (Phase 5.2). FFI's mo_* bundles
// have FFV's layout (Res/Chara/Map/<NAME>/: frames as Sprites, a SpriteAtlas, anim_info; no dependencies), so
// each is opened whole (ff1-cache/mapobject, extractor), its assets go into ResourceManager.completeAssetDic at
// FFI's own addresses and a path-table group of the bundle's name (FFV: mo_ff5_n011_c00[Default_00]), and a
// mapobject row 1000 + FFI id names it (FfiMapRows.MapObject). FfiMaps points FFI's entities at those rows.
// Like FfiEffect / FfiBattleEffects. FFV's rows and groups are never touched (FFI's names are mo_ff1_* / mo_ff4_*).
internal static class FfiMapObjects
{
    private static string Dir => Path.Combine(CacheSprites.CacheRoot, "mapobject");
    // FFI's map effects (torches, light: ef_ff1_m_*; Prefabs/EffectPrefab, Materials/...) depend on FFI's effects
    // meshes and textures (FfiDeps); the ones FFV ships itself (path group already there) keep FFV's (FfvId)
    private static string EffectDir => Path.Combine(CacheSprites.CacheRoot, "effects", "map");
    // FFI's event effects (story scenes: the Astos transformation, the canal, the airship rising, the crystals;
    // ef_ff1_e_*), same form; the opening's crystal effect ef_ff1_e_015 is Opening's own bundle (one copy only)
    private static string EventDir => Path.Combine(CacheSprites.CacheRoot, "effects", "event");
    private static readonly HashSet<string> NotHere = new() { "ef_ff1_e_015" };
    private static readonly Dictionary<int, int> _ffv = new();

    // FFI's mapobject id -> the row to use (ours 1000 + id, or FFV's own for the effects FFV ships); 0 = none
    internal static int Row(int ffiId)
    {
        if (_ffv.Count == 0) foreach (var (f, v) in FfiMapRows.FfvMapObject) _ffv[f] = v;
        return Has(ffiId) ? 1000 + ffiId : _ffv.TryGetValue(ffiId, out int v2) ? v2 : 0;
    }
    private static readonly Dictionary<string, UnityEngine.Object> _assets = new();
    private static readonly List<AssetBundle> _bundles = new();
    internal static readonly HashSet<int> Ids = new();       // our mapobject ids whose bundle loaded
    private static bool _loaded, _rows;

    // true when FFI's field sprite is usable as mapobject 1000 + FFI id (after Load)
    internal static bool Has(int ffiId) => Ids.Contains(1000 + ffiId);
    // true when our mapobject row (any id: 1000 + FFI id, or 1900 + FFIII job for the sellers' FFIII sprites) loaded
    internal static bool HasRow(int row) => Ids.Contains(row);

    // opens the bundles and registers the assets (needs the path table)
    internal static void Load(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm)
    {
        if (_loaded) return;
        _loaded = true;
        Load(pm, Dir, "field-sprite");
        if (FfiDeps.Load())
        {
            Load(pm, EffectDir, "map-effect");
            Load(pm, EventDir, "event-effect");
        }
    }

    private static void Load(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm,
        string dir, string what)
    {
        string file = Path.Combine(dir, "manifest.tsv");
        if (!File.Exists(file)) { Plugin.L.LogWarning($"[MAPOBJ] missing {file} (run the extractor): FFI's maps without people"); return; }
        try
        {
            var manifest = new Dictionary<string, List<(string key, string address)>>();
            foreach (var line in File.ReadAllLines(file))
            {
                var p = line.Split('\t');
                if (p.Length < 3) continue;
                if (!manifest.TryGetValue(p[0], out var l)) manifest[p[0]] = l = new();
                l.Add((p[1], p[2]));
            }
            // one bundle can be several of FFI's mapobject ids (mo_ff1_e101_c00, the "!" mark: 153, 155..159)
            var byName = new Dictionary<string, List<int>>();
            foreach (var line in FfiMapRows.MapObject)
            {
                var p = line.Split(',');
                if (!byName.TryGetValue(p[1], out var ids)) byName[p[1]] = ids = new();
                ids.Add(int.Parse(p[0]));
            }
            int bundles = 0;
            foreach (var (name, entries) in manifest)
            {
                if (pm.ContainsKey(name) || NotHere.Contains(name)) continue;
                string path = Path.Combine(dir, name + ".bundle");
                var b = File.Exists(path) ? AssetBundle.LoadFromFile(path) : null;
                if (b == null) { Plugin.L.LogWarning($"[MAPOBJ] could not open {path}"); continue; }
                _bundles.Add(b);
                var names = b.GetAllAssetNames();
                var group = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
                foreach (var (key, address) in entries)
                {
                    var obj = Load(b, names, address);
                    if (obj == null) continue;
                    obj.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    _assets[address] = obj;
                    if (!group.ContainsKey(key)) group.Add(key, address);
                }
                if (group.Count == 0)
                {
                    if (bundles == 0) Plugin.L.LogWarning($"[MAPOBJ] {name}: nothing loaded; {names.Length} names, e.g. {(names.Length > 0 ? names[0] : "-")}; manifest e.g. {entries[0].address}");
                    continue;
                }
                pm.Add(name, group);
                if (byName.TryGetValue(name, out var rows)) foreach (int id in rows) Ids.Add(id);
                bundles++;
            }
            Plugin.L.LogInfo($"[MAPOBJ] {bundles} FFI {what} bundles; {_assets.Count} assets, {Ids.Count} mapobject rows usable so far");
        }
        catch (Exception e) { Plugin.L.LogError("[MAPOBJ] " + e); }
    }

    // frames are Sprites (their .png also holds the Texture2D: ask for the Sprite), the rest as they are; the
    // names keep their case here (compared without case)
    private static UnityEngine.Object Load(AssetBundle b, string[] names, string address)
    {
        string lower = address.ToLowerInvariant() + ".";
        foreach (var n in names)
        {
            if (!n.StartsWith(lower, StringComparison.OrdinalIgnoreCase)) continue;
            var type = n.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? Il2CppInterop.Runtime.Il2CppType.Of<Sprite>() : Il2CppInterop.Runtime.Il2CppType.Of<UnityEngine.Object>();
            return b.LoadAsset(n, type);
        }
        return null;
    }

    // the rows (needs the master data) and our assets kept in FFV's cache; every tick
    private static readonly AssetWatch _watch = new();
    internal static void Tick()
    {
        if (!_loaded) return;
        if (!_rows)
        {
            var mo = MasterManager.Instance?.GetList<Mapobject>();
            if (mo != null && mo.Count > 0)
            {
                int n = 0;
                foreach (var line in FfiMapRows.MapObject)
                {
                    int id = int.Parse(line.Substring(0, line.IndexOf(',')));
                    if (Ids.Contains(id) && !mo.ContainsKey(id)) { mo.Add(id, new Mapobject(line)); n++; }
                }
                _rows = true;
                Plugin.L.LogInfo($"[MAPOBJ] {n} mapobject rows added (1000 + FFI id)");
            }
        }
        var dic = ResourceManager.Instance?.completeAssetDic;
        if (dic == null) return;
        if (!_watch.Changed(dic, _assets.Count)) return;
        foreach (var kv in _assets)
        {
            if (!dic.ContainsKey(kv.Key)) dic.Add(kv.Key, kv.Value);
            else if (dic[kv.Key] == null || dic[kv.Key].Pointer != kv.Value.Pointer) dic[kv.Key] = kv.Value;
        }
        _watch.Checked(dic, _assets.Count);
    }
}
