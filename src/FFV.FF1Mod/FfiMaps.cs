using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using BepInEx.Configuration;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI's towns and dungeons as maps of their own (Phase 5.1, MASTER-PLAN), next to FFV's, the way WorldMap does
// the world map:
//   map rows       1000 + FFI map id (FfiMapRows.Map, tools/maps/gen.py), area 1000 + FFI area id
//   asset group    FFI's group + "_ff1" (map_20011_ff1), files at Res/Map/<package>_ff1/... (FFV: map_20011,
//                  Res/Map/Map_20011/...); the map and package names stay FFI's (most are FFV's names too:
//                  FFV derives map behaviour from the name)
//   files          BepInEx/ff1-cache/map/<package> (extractor): every file the package names, the tilesets
// FFV's rows, groups and addresses are never touched. For now (no events yet, Phase 5.2 / 6.3) a map keeps
// no event entities or scripts, and its default entities keep only FFV-safe object types (Kept); map changes
// lead to our maps, and the world map's entrances (WorldMap.TrimEntities) to these.
// [Map] Places = FFI (with [Map] World = FFI) / Off. Test: STARTMAP=1002 STARTPOINT=1 tools/autotest.sh.
internal static class FfiMaps
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => WorldMap.On && Mode?.Value == "FFI";
    private const string Root = "Assets/GameAssets/Serial/Res/Map/";
    // default-entity object types kept for now: 0 entry points, 1 tile-animation areas, 3 map changes (target
    // moved to our map id, Retarget), 19 collisions, 20 teleport points. Dropped until their sprites / ids are
    // mapped (5.2): 4 / 6 / 7 / 8 NPCs, objects, chests, 11 / 13 / 18 effects and event triggers.
    private static readonly HashSet<int> Kept = new() { 0, 1, 3, 19, 20 };
    internal const int MapChange = 3;

    // a map change (object type 3): FFI's map id -> ours (1000 + id; FFI's world map 1 -> WorldMap's 1001). All
    // 669 of FFI's map changes are plain (no script), and point ids are kept as they are.
    internal static void Retarget(JsonNode obj)
    {
        if (obj["properties"] is not JsonArray props) return;
        foreach (var p in props)
            if ((string?)p?["name"] == "map_id") p!["value"] = 1000 + (int)p["value"]!;
    }

    internal static readonly Dictionary<string, Il2CppSystem.Object> Ours = new();   // address -> our object
    private static bool _built, _rows;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Map", "Places", "FFI",
            new ConfigDescription(
                "FFI = FFI's towns and dungeons as maps 1002+ (with [Map] World = FFI; from ff1-cache/map). For now " +
                "without people, chests, doors or events. Off = none.",
                new AcceptableValueList<string>("FFI", "Off")));
    }

    // WorldMap.Tick calls this every frame; true once the files and rows are in
    internal static void Tick(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm,
        string cacheDir)
    {
        if (!On) return;
        if (!_built) { _built = true; Build(pm, cacheDir); }
        if (!_rows) _rows = AddRows();
    }

    private static void Build(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm,
        string cacheDir)
    {
        int packages = 0, files = 0;
        foreach (var (ffiGroup, package) in FfiMapRows.Packages)
        {
            string dir = Path.Combine(cacheDir, package);
            if (!File.Exists(Path.Combine(dir, "package.json"))) { Plugin.L.LogWarning($"[MAPS] missing {dir} (run the extractor)"); continue; }
            string group = ffiGroup + "_ff1", folder = Root + package + "_ff1/";
            if (pm.ContainsKey(group)) continue;
            var table = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            void Put(string key, Il2CppSystem.Object obj)
            {
                table.Add(key, folder + key);
                Ours[folder + key] = obj;
                files++;
            }
            var pkg = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "package.json")))!;
            pkg["asset_group_name"] = group;
            foreach (var m in pkg["map"]!.AsArray())
            {
                var map = m!.AsObject();
                map["entity"] = new JsonArray();
                map["script"] = new JsonArray();
                foreach (var (k, v) in map.ToList())
                {
                    if (k == "name" || v is not JsonValue jv || !jv.TryGetValue<string>(out var asset)) continue;
                    string text = File.ReadAllText(Path.Combine(dir, asset + ".json"));
                    if (k == "entity_default") text = TrimEntities(text, out _);
                    Put(asset, Text(asset, text));
                }
            }
            foreach (var t in pkg["texture"]!.AsArray())
            {
                string asset = (string)t!["asset"]!;
                var tex = Texture(Path.Combine(dir, asset + ".png"), asset);
                if (tex != null) Put(asset, tex);
                else Plugin.L.LogWarning($"[MAPS] {package}: missing tileset {asset}.png");
            }
            Put("package", Text("package", pkg.ToJsonString()));
            pm.Add(group, table);
            packages++;
        }
        Plugin.L.LogInfo($"[MAPS] {packages} FFI town / dungeon packages, {files} files (groups *_ff1)");
    }

    private static bool AddRows()
    {
        var mm = MasterManager.Instance;
        var maps = mm?.GetList<Map>();
        var areas = mm?.GetList<Area>();
        if (maps == null || areas == null || maps.Count == 0) return false;
        int n = 0;
        foreach (var line in FfiMapRows.Map)
        {
            int id = int.Parse(line.Substring(0, line.IndexOf(',')));
            if (!maps.ContainsKey(id)) { maps[id] = new Map(line); n++; }      // never overwrite
        }
        foreach (var line in FfiMapRows.Area)
        {
            int id = int.Parse(line.Substring(0, line.IndexOf(',')));
            if (!areas.ContainsKey(id)) areas[id] = new Area(line);
        }
        var dict = MessageManager.Instance?.GetMessageDictionary();
        if (dict != null) foreach (var (k, v) in FfiMapRows.Messages) if (!dict.ContainsKey(k)) dict[k] = v;
        var c = maps[1002];
        Plugin.L.LogInfo($"[MAPS] {n} map rows added; check map 1002 = {c.MapName} group {c.AssetName} bgm {c.BgmId} area {c.AreaId}");
        return true;
    }

    private static string TrimEntities(string json, out int dropped)
    {
        var root = JsonNode.Parse(json)!;
        int gone = 0;
        void Walk(JsonArray layers)
        {
            foreach (var l in layers)
            {
                if (l?["layers"] is JsonArray sub) Walk(sub);
                if (l?["objects"] is not JsonArray objs) continue;
                for (int i = objs.Count - 1; i >= 0; i--)
                {
                    int type = -1;
                    if (objs[i]?["properties"] is JsonArray props)
                        foreach (var p in props)
                            if ((string?)p?["name"] == "object_type") type = (int)p!["value"]!;
                    if (!Kept.Contains(type)) { objs.RemoveAt(i); gone++; }
                    else if (type == MapChange) Retarget(objs[i]!);
                }
            }
        }
        if (root["layers"] is JsonArray top) Walk(top);
        dropped = gone;
        return root.ToJsonString();
    }

    private static TextAsset Text(string name, string text)
    {
        var ta = new TextAsset(text) { name = name.Substring(name.LastIndexOf('/') + 1) };
        ta.hideFlags = HideFlags.HideAndDontSave;
        return ta;
    }

    private static Texture2D Texture(string png, string name)
    {
        if (!File.Exists(png)) return null;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(png))) return null;
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.name = name;
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }
}
