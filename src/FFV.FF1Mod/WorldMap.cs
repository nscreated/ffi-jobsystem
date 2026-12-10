using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Entity.Field;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI world map in place of FFV's (switch [Map] World = FFV | FFI, default FFV). Files come from
// BepInEx/ff1-cache/map (tools/extractor: FFI bundles map_10010 + map_far_world, at their Res/Map paths).
// FFV loads the world map through ResourceManager.completeAssetDic under the same addresses FFI uses
// (recon: [Recon] WorldMap, docs/RECENT-FINDINGS.md): the package (file list) at the title, then the
// tileset, tilemap, entities, attribute, collision, encounter grid, transportation, and the far-BG water
// textures. Each of those addresses is pre-filled with FFI's object and re-replaced every frame if FFV's
// own arrives. FFI's tileset (Map_10010) is renamed to FFV's wmap_chip_001 in package and tilemap.
// No random battles for now (map row 1 steps 30000). Trimmed for now (no towns, no story): the package keeps no event entities / scripts, and the default
// entities drop object types 3 and 11 (see TrimEntities); buildings get FFI sprites (Buildings). The Corneria bridge is shown built.
// Start: FFI's start point, object_id 2 = outside Corneria (StartMap reads StartPoint).
internal sealed class WorldMap : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => Mode != null && Mode.Value == "FFI";
    internal const int StartPoint = 2;          // FFI INT_MAP_POINTIN: "2:Corneria town" (2320, 2512)

    private const string Root = "Assets/GameAssets/Serial/Res/Map/";
    private const string Tileset = "wmap_chip_001";   // FFV's tileset name; FFI's image is registered under it
    private static readonly string[] Json = { "tilemap", "entity_default", "attribute", "collision", "transportation", "encount_grid" };
    // FFI-specific far-BG water textures (coastline mask, ripples); FFV's own sea / river / noise textures
    // are generic and stay. The water shader scrolls them: Repeat wrap.
    private static readonly string[] Far = { "Map_10010_water_controller", "Map_10010_water_ripples" };

    private readonly Dictionary<string, Il2CppSystem.Object> _ours = new();   // address -> our object
    private readonly HashSet<string> _logged = new();
    private bool _ready, _failed, _noEncounters;

    // No random battles on the world map for now (FFI's grid numbers point at unrelated FFV encounter
    // areas): replace map row 1 (Map_10010) with a copy whose required steps are 30000. True when done.
    private const string WorldRow = "1,Map_10010,map_10010,None,1,2,0,0,{0},{0},0,0,1,1,1,3,0,1,1,0";
    private const int NoEncounterSteps = 30000;
    private static bool NoEncounters()
    {
        var mm = Last.Data.Master.MasterManager.Instance;
        var maps = mm?.GetList<Last.Data.Master.Map>();
        if (maps == null || !maps.ContainsKey(1)) return false;
        if (maps[1].RequiredStepsMin == NoEncounterSteps) return true;
        maps[1] = new Last.Data.Master.Map(string.Format(WorldRow, NoEncounterSteps));
        Plugin.L.LogInfo($"[WORLD] map 1: encounters off (steps {maps[1].RequiredStepsMin}-{maps[1].RequiredStepsMax})");
        return true;
    }

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Map", "World", "FFV",
            new ConfigDescription(
                "FFI = replace FFV's world map with FFI's (from ff1-cache/map, run the extractor), start outside Corneria; " +
                "towns, events and encounters stay out for now. FFV = stock world map.",
                new AcceptableValueList<string>("FFV", "FFI")));
        if (!On) return;
        try { IL2CPPChainloader.AddUnityComponent<WorldMap>(); }
        catch (Exception e) { Plugin.L.LogError("[WORLD] could not start: " + e); }
    }

    private static string CacheDir => Path.Combine(CacheSprites.CacheRoot, "map");

    public void Update() => Tick();
    public void LateUpdate() => Tick();

    private void Tick()
    {
        if (_failed) return;
        try
        {
            var rm = ResourceManager.Instance;
            var dic = rm?.completeAssetDic;
            if (dic == null) return;
            if (!_ready)
            {
                var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
                if (pm == null) return;
                if (!Build(pm)) { _failed = true; return; }
                _ready = true;
            }
            if (!_noEncounters) _noEncounters = NoEncounters();
            Buildings();
            foreach (var kv in _ours)
            {
                if (dic.ContainsKey(kv.Key))
                {
                    var cur = dic[kv.Key];
                    if (cur != null && cur.Pointer == kv.Value.Pointer) continue;
                    dic[kv.Key] = kv.Value;
                    if (_logged.Add(kv.Key)) Plugin.L.LogInfo($"[WORLD f{Time.frameCount}] replaced FFV's {kv.Key} ({(cur == null ? "null" : cur.GetIl2CppType().Name)})");
                }
                else
                {
                    dic.Add(kv.Key, kv.Value);
                }
            }
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[WORLD] " + e);
            _failed = true;
        }
    }

    // Loads the FFI files, trims them, registers the addresses. Returns false (and logs) if files are missing.
    private bool Build(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm)
    {
        string dir = Path.Combine(CacheDir, "Map_10010");
        if (!File.Exists(Path.Combine(dir, "package.json")))
        {
            Plugin.L.LogWarning($"[WORLD] missing {dir} (run the extractor); keeping FFV's world map");
            return false;
        }
        // package: no event entities / scripts for now
        var pkg = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "package.json")))!;
        // tileset under FFV's name (wmap_chip_001): FFV's loader / tile builder may expect it
        pkg["texture"] = new JsonArray(new JsonObject { ["name"] = Tileset, ["asset"] = Tileset });
        foreach (var m in pkg["map"]!.AsArray())
        {
            m!["entity"] = new JsonArray();
            m["script"] = new JsonArray();
        }
        AddText(Root + "Map_10010/package", pkg.ToJsonString());

        var bridge = FindArea(File.ReadAllText(Path.Combine(dir, "Map_10010", "entity_default.json")), "橋");
        foreach (var name in Json)
        {
            string file = Path.Combine(dir, "Map_10010", name + ".json");
            if (!File.Exists(file)) { Plugin.L.LogWarning($"[WORLD] missing {file}"); return false; }
            string text = File.ReadAllText(file);
            if (name == "entity_default") text = TrimEntities(text);
            if (name == "tilemap") text = FinalFrames(RenameTileset(text), bridge, "bridge");
            if (name == "transportation") text = PadTransportation(text);
            AddText($"{Root}Map_10010/Map_10010/{name}", text);
        }

        // tileset: FFI ships it as Map_10010.png; registered under FFV's tileset name (wmap_chip_001)
        var tex = LoadTexture(Path.Combine(dir, "Map_10010.png"), "Map_10010");
        if (tex == null) { Plugin.L.LogWarning("[WORLD] missing tileset Map_10010.png"); return false; }
        tex.name = Tileset;
        _ours[Root + "Map_10010/" + Tileset] = tex;

        // far-BG water textures (FFV loads them as Sprites)
        foreach (var name in Far)
        {
            var t = LoadTexture(Path.Combine(CacheDir, "Map_Far", "map_far_world", name + ".png"), name);
            if (t == null) continue;
            t.wrapMode = TextureWrapMode.Repeat;
            var s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            s.name = name;
            s.hideFlags = HideFlags.HideAndDontSave;
            _ours[$"{Root}Map_Far/map_far_world/{name}"] = s;
        }
        // minimap (GPS): FFV's map 1 shows world1 variant 1; FFI's first map-1 row is also variant 1
        foreach (var name in new[] { "gps_screen_1", "gps_overlay_1" })
        {
            var t = LoadTexture(Path.Combine(CacheSprites.CacheRoot, "gps", "World1", name + ".png"), name);
            if (t == null) { Plugin.L.LogWarning($"[WORLD] missing gps {name} (run the extractor)"); continue; }
            t.filterMode = FilterMode.Bilinear;
            var s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            s.name = name;
            s.hideFlags = HideFlags.HideAndDontSave;
            _ours[$"Assets/GameAssets/Serial/Res/World/Gps/World1/{name}"] = s;
        }
        Plugin.L.LogInfo($"[WORLD] FFI world map ready: {_ours.Count} addresses, {_buildings.Count} buildings");
        return true;
    }

    private void AddText(string address, string text)
    {
        var ta = new TextAsset(text) { name = address.Substring(address.LastIndexOf('/') + 1) };
        ta.hideFlags = HideFlags.HideAndDontSave;
        _ours[address] = ta;
    }

    // Object types dropped from FFI's default entities for now:
    //   3 map change (town / dungeon entrances; FFI map ids),
    //   11 screen / effect entities (FFI effect ids).
    // Kept: 5 buildings (asset id set to FFV's 244, see FfvBuildingAsset; Buildings() swaps in FFI's sprite),
    //   0 entry points, 1 tile-animation areas (bridge, canal, rotting earth: without them those tiles
    // cycle through all frames), 19 building collisions, 20 teleport points.
    private static readonly HashSet<int> Dropped = new() { 3, 11 };
    // FFI building objects: mapobject asset id -> sprite bundle (FFI mapobject 163..168).
    private static readonly Dictionary<int, string> BuildingBundle = new()
    {
        [163] = "mo_ff1_b030_c00", [164] = "mo_ff1_b031_c00", [165] = "mo_ff1_b032_c00",
        [166] = "mo_ff1_b033_c00", [167] = "mo_ff1_b034_c00", [168] = "mo_ff1_b035_c00",
    };
    private sealed class Building { public string Name, Bundle; public Vector2 Expected; public Sprite Sprite; public FieldMapObjectDefault Entity; }
    private static readonly List<Building> _buildings = new();

    // FFI's building asset ids (163..168) make FFV's map load hang; FFV's own world-map castles use
    // mapobject 244, which loads there. The FFI sprite is put on top afterwards (Buildings).
    private const int FfvBuildingAsset = 244;
    private static void SetAssetId(JsonNode o, int id)
    {
        if (o["properties"] is JsonArray props)
            foreach (var p in props)
                if ((string?)p?["name"] == "asset_id") p!["value"] = id;
    }

    private static void RecordBuilding(JsonNode o)
    {
        int asset = 0;
        if (o["properties"] is JsonArray props)
            foreach (var p in props)
                if ((string?)p?["name"] == "asset_id") asset = (int)p!["value"]!;
        if (!BuildingBundle.TryGetValue(asset, out var bundle)) return;
        float x = (float)(double)o["x"]!, y = (float)(double)o["y"]!;
        float w = o["width"] != null ? (float)(double)o["width"]! : 16f;
        // Tiled tile object: (x, y) = bottom-left in map pixels; field coordinates: (x - 2048, 2048 - y),
        // checked on the spawn point (2320, 2512) -> (280, -456) at the tile centre.
        var b = new Building { Name = (string?)o["name"] ?? "", Bundle = bundle, Expected = new Vector2(x - 2048f + w / 2f, 2048f - y) };
        b.Sprite = CacheSprites.LoadPng(Path.Combine(CacheSprites.CacheRoot, "chara", "ff1", bundle, "Default_00.png"), "FFB_" + bundle);
        if (b.Sprite != null) _buildings.Add(b);
    }

    private float _nextBuildings;
    private bool _buildingsLogged;

    // Puts FFI's building sprites on the world map's building entities (matched by position), and keeps them.
    private void Buildings()
    {
        if (_buildings.Count == 0 || Time.unscaledTime < _nextBuildings) return;
        _nextBuildings = Time.unscaledTime + 0.25f;
        var all = UnityEngine.Object.FindObjectsOfType<FieldMapObjectDefault>();
        if (all == null || all.Length == 0) return;
        if (!_buildingsLogged)
        {
            _buildingsLogged = true;
            foreach (var e in all)
                Plugin.L.LogInfo($"[WORLD] map object '{e.name}' at {e.transform.position} sprite {(e.SpriteRenderer?.sprite != null ? e.SpriteRenderer.sprite.name : "null")}");
        }
        foreach (var b in _buildings)
        {
            if (b.Entity == null)
            {
                float best = 64f;
                foreach (var e in all)
                {
                    var p = e.transform.position;
                    float d = Vector2.Distance(new Vector2(p.x, p.y), b.Expected);
                    if (d < best) { best = d; b.Entity = e; }
                }
                if (b.Entity == null) continue;
                Plugin.L.LogInfo($"[WORLD] building {b.Bundle} ({b.Name}) -> entity at {b.Entity.transform.position} (expected {b.Expected})");
            }
            var sr = b.Entity.SpriteRenderer;
            if (sr != null && sr.sprite != b.Sprite) sr.sprite = b.Sprite;
        }
    }

    private static string TrimEntities(string json)
    {
        var root = JsonNode.Parse(json)!;
        int kept = 0, dropped = 0;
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
                    if (Dropped.Contains(type)) { objs.RemoveAt(i); dropped++; continue; }
                    if (type == 5) { RecordBuilding(objs[i]!); SetAssetId(objs[i]!, FfvBuildingAsset); }
                    kept++;
                }
            }
        }
        if (root["layers"] is JsonArray top) Walk(top);
        Plugin.L.LogInfo($"[WORLD] entity_default: kept {kept}, dropped {dropped} (types 3, 11)");
        return root.ToJsonString();
    }

    // FFV's transportation has 7 layers (one per vehicle type), FFI's 4: add all-zero layers (vehicle cannot
    // move anywhere) up to FFV's count.
    private const int FfvTransportLayers = 7;
    private static string PadTransportation(string json)
    {
        var root = JsonNode.Parse(json)!;
        var layers = root["layers"]!.AsArray();
        int had = layers.Count;
        while (layers.Count < FfvTransportLayers)
        {
            var copy = JsonNode.Parse(layers[0]!.ToJsonString())!;
            int n = layers.Count + 1;
            copy["id"] = n;
            copy["name"] = $"Transportation{n:00}";
            var data = copy["data"]!.AsArray();
            for (int i = 0; i < data.Count; i++) data[i] = 0;
            layers.Add(copy);
        }
        Plugin.L.LogInfo($"[WORLD] transportation: {had} layers, padded to {layers.Count}");
        return root.ToJsonString();
    }

    // A tile-animation area (object_type 1) whose name contains `part`: (col, row, cols, rows) in tiles.
    private static (int c, int r, int w, int h)? FindArea(string entityJson, string part)
    {
        var root = JsonNode.Parse(entityJson)!;
        (int, int, int, int)? found = null;
        void Walk(JsonArray layers)
        {
            foreach (var l in layers)
            {
                if (l?["layers"] is JsonArray sub) Walk(sub);
                if (l?["objects"] is not JsonArray objs) continue;
                foreach (var o in objs)
                {
                    var name = (string?)o?["name"] ?? "";
                    if (found != null || !name.Contains(part)) continue;
                    bool area = false;
                    if (o!["properties"] is JsonArray props)
                        foreach (var p in props)
                            if ((string?)p?["name"] == "object_type" && (int)p!["value"]! == 1) area = true;
                    if (area)
                        found = ((int)(double)o["x"]! / 16, (int)(double)o["y"]! / 16, (int)(double)o["width"]! / 16, (int)(double)o["height"]! / 16);
                }
            }
        }
        if (root["layers"] is JsonArray top) Walk(top);
        return found;
    }

    // Shows the end state of a tile-animation area (e.g. the Corneria bridge built, user decision
    // 2026-12-09): every animated tile in the area becomes its last animation frame, in every tile layer.
    private static string FinalFrames(string json, (int c, int r, int w, int h)? area, string label)
    {
        if (area == null) { Plugin.L.LogWarning($"[WORLD] {label}: tile-animation area not found"); return json; }
        var root = JsonNode.Parse(json)!;
        var ts = root["tilesets"]![0]!;
        int first = (int)ts["firstgid"]!;
        var last = new Dictionary<int, int>();
        if (ts["tiles"] is JsonArray tiles)
            foreach (var t in tiles)
                if (t?["animation"] is JsonArray frames && frames.Count > 0)
                    last[(int)t["id"]!] = (int)frames[frames.Count - 1]!["tileid"]!;
        int changed = 0;
        void Walk(JsonArray layers)
        {
            foreach (var l in layers)
            {
                if (l?["layers"] is JsonArray sub) Walk(sub);
                if ((string?)l?["type"] != "tilelayer" || l!["data"] is not JsonArray data) continue;
                int width = (int)l["width"]!;
                var (c0, r0, w, h) = area.Value;
                for (int r = r0; r < r0 + h; r++)
                    for (int c = c0; c < c0 + w; c++)
                    {
                        int gid = (int)data[r * width + c]!;
                        if (gid > 0 && last.TryGetValue(gid - first, out var end)) { data[r * width + c] = end + first; changed++; }
                    }
            }
        }
        if (root["layers"] is JsonArray top) Walk(top);
        Plugin.L.LogInfo($"[WORLD] {label}: {changed} tiles set to their final animation frame");
        return root.ToJsonString();
    }

    private static string RenameTileset(string json)
    {
        var root = JsonNode.Parse(json)!;
        foreach (var ts in root["tilesets"]!.AsArray())
        {
            ts!["name"] = Tileset;
            ts["image"] = Tileset + ".png";
        }
        return root.ToJsonString();
    }

    private static Texture2D LoadTexture(string png, string name)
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
