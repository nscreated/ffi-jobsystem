using HarmonyLib;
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

// FFI world map as its own map, next to FFV's (switch [Map] World = FFV | FFI, default FFI).
// FFV's world map (map 1) and everything it uses stay untouched. The FFI map is map row 1001 with
//   asset group  map_10010_ff1      files at Res/Map/Map_10010_ff1/...   (FFV: map_10010, Res/Map/Map_10010/)
//   far BG       map_far_world_ff1  FFI's coastline mask + ripples; FFV's generic water textures shared
//   minimap      gps row 1001, group world1_ff1 (FFI's images)
//   music        bgm 1070 (FfiMusic)
// served from BepInEx/ff1-cache/map + gps (tools/extractor). Each file goes into
// ResourceManager.completeAssetDic at its own address; a path-table group mirrors FFV's entries (MirrorGroup).
// The map / package name stays "Map_10010": FFV derives world-map behaviour from it, and any other name
// leaves the map entry hanging on the loading screen (tested: Map_11010, Map_10010_ff1, also with FFV's
// own files). Row 1001: area of FFV's world, no map script (see MapRow), FFI's world theme; random battles only with FFI's
// monsters ([Monsters] Ffi = On: FFI's encounter grid and steps), otherwise none (steps 30000).
// Trimmed for now (no towns, no story): the package keeps no event entities / scripts, and the default
// entities drop object types 3 and 11 (see TrimEntities); buildings get FFI sprites (Buildings). Without FFI's
// story the Corneria bridge is shown built; with it, FFI's flags build it.
// Start: map 1001, FFI's start point, object_id 2 = outside Corneria (StartMap reads MapId / StartPoint).
// Test: tools/autotest.sh (AutoTest) reports "loaded map=1001 ... gps ... id=1001".
internal sealed class WorldMap : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => Mode != null && Mode.Value == "FFI";
    private const int FfiStartPoint = 2;        // FFI INT_MAP_POINTIN: "2:Corneria town" (2320, 2512)
    // a test copy of FFV's own files (SourceDir) has no point 2: FFV's opening point 1000
    internal static int StartPoint => string.IsNullOrEmpty(SourceDir?.Value) ? FfiStartPoint : 1000;
    internal const int MapId = 1001;            // 1000 + FFI's map id 1
    // map / package name must stay FFV's (see top); the group and the file folder are new
    private const string MapName = "Map_10010", Group = "map_10010_ff1", Folder = "Map_10010_ff1";
    private const string FfvMapName = "Map_10010", FfvGroup = "map_10010";
    // far background (water): FFI's coastline mask + ripples in a group of their own; FFV's generic sea /
    // river / noise / vortex textures are shared (the new group's other keys point at FFV's addresses)
    private const string FfvFarGroup = "map_far_world", FarGroup = "map_far_world_ff1";
    private static readonly string[] Far = { "Map_10010_water_controller", "Map_10010_water_ripples" };

    private const string Root = "Assets/GameAssets/Serial/Res/Map/";
    private const string Tileset = "wmap_chip_001";   // FFV's tileset name; FFI's image is registered under it
    private static readonly string[] Json = { "tilemap", "entity_default", "attribute", "collision", "transportation", "encount_grid" };
    private readonly Dictionary<string, Il2CppSystem.Object> _ours = new();     // address -> our object
    private readonly Dictionary<string, Il2CppSystem.Object> _staged = new();   // FFV-style address -> our object
    private bool _ready, _failed, _rows, _resident;
    private string _openingScript, _openingEntities;

    // FFV keeps its far-BG sprites resident by group (FieldResourceLoader.SpriteList map_far_world): same
    // names for our far group (FFV's entry stays as it is). True when done.
    private static bool Resident()
    {
        var fr = Last.Map.FieldResourceLoader.instance;
        if (fr?.SpriteList == null || !fr.SpriteList.ContainsKey(FfvFarGroup)) return false;
        if (!fr.SpriteList.ContainsKey(FarGroup))
        {
            var names = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var n in fr.SpriteList[FfvFarGroup]) names.Add(n);
            fr.SpriteList.Add(FarGroup, names);
            Plugin.L.LogInfo($"[WORLD] resident sprites: {FarGroup} added ({names.Count}, as {FfvFarGroup})");
        }
        return true;
    }

    // Master rows for map 1001, modelled on FFV's map 1 row:
    //   map: script 1 and area 1 (FFV's world), bgm = FFI's world theme (FfiMusic.WorldBgm) when it loaded,
    //        else FFV's (2); no random battles (steps 30000: FFI's grid numbers point at unrelated FFV areas);
    //   gps (minimap): world1 variant 1 for now, own point group with no points (FFV's town icons would be
    //        at FFV positions).
    // script_id: with FFI's maps (FfiMaps.On) FFI's world entry script sc_map_10010 as map_script 1051 (1000 + FFI's
    // 51; served in our package with FFI's entity sets, Phase 6 stage 5 step 0): it shows the entity set of the
    // story's state (bridge, pirates, canal, airship). Otherwise 0: FFV's lookup of a script missing from the
    // package falls back to sc_e_0001 = FFI's opening (seen with [Recon] Scripts = Log when re-entering from a town)
    private const string MapRow = "{0},{1},{2},None,{6},{3},0,0,{4},0,{5},1,1,3,0,1,1,0";
    internal const int MapScriptId = 1051;
    private const string MapScriptRow = "1051,sc_map_10010";
    // encounters: without FFI monsters none (steps 30000, FFV's grid 1); with [Monsters] Ffi = On FFI's own
    // world encounters: FFI's steps and grid 11 (FFI's grid 1 under a new id, FfiMonsters). FFI's range is 150-200,
    // but the counter grows by the terrain's subtract_steps (FFI's foot_information 6, FFV's 5; the map row's value
    // is not used), so 5/6 of it keeps FFI's ~25-33 steps between battles (issue #14b)
    private static string Steps => FfiMonsters.On ? "125,167,5" : "30000,30000,0";
    private static int EncounterGrid => FfiMonsters.On ? 6 : 1;
    private const string GpsRow = "{0},{0},{0}," + GpsGroup + ",gps_overlay_1,gps_screen_1,256,256";
    // minimap images: FFI's, in a path-table group of their own (FFV's world1 stays as it is)
    private const string FfvGpsGroup = "world1", GpsGroup = "world1_ff1";
    private const string GpsGroupRow = "{0},{1},{2}";
    // FFI's world-map points (town / dungeon icons; ff1-cache/gps/World1/points.json, extractor): gps_point
    // ids 1000 + FFI id in point group 1001; their areas as area rows 1000 + FFI area id named with FFI's
    // English names (message keys MSG_FF1_AREA_NN). FFV's points (1..109) and areas (1..86) stay as they are.
    private const int PointBase = 1000, AreaBase = 1000;
    // FFV caches gps row 1 for map 1001 (it does not find our row by map id; seen in AutoTest's gps line):
    // while on map 1001, re-cache with gps row 1001 (FFI's minimap images).
    private float _nextGps;
    private void FixGps()
    {
        if (Time.unscaledTime < _nextGps) return;
        _nextGps = Time.unscaledTime + 0.5f;
        var ui = Last.Map.MapUIManager.Instance;
        var g = ui?.GetGpsCommonData();
        if (g == null || g.MapId != MapId || g.GpsId == MapId) return;
        int w = g.MapSize.Width, h = g.MapSize.Height;
        ui.CacheGpsData(MapId, w, h, MapId);
        // the minimap overlay was already loaded from row 1 (FFV's world) during map setup: load again
        ui.LoadGpsAsset(null);
        Plugin.L.LogInfo($"[WORLD] gps for map {MapId}: row {g.GpsId} -> {ui.GetGpsCommonData()?.GpsId} ({w}x{h})");
    }

    private static bool AddRows()
    {
        var mm = Last.Data.Master.MasterManager.Instance;
        var maps = mm?.GetList<Last.Data.Master.Map>();
        var gps = mm?.GetList<Last.Data.Master.Gps>();
        var groups = mm?.GetList<Last.Data.Master.GpsPointGroup>();
        if (maps == null || gps == null || groups == null || maps.Count == 0 || gps.Count == 0) return false;
        int bgm = FfiMusic.Ready && GameContext.Ffi ? FfiMusic.WorldBgm : 2;
        int script = 0;
        if (FfiMaps.On)
        {
            var ms = mm.GetList<Last.Data.Master.MapScript>();
            if (ms != null) { if (!ms.ContainsKey(MapScriptId)) ms[MapScriptId] = new Last.Data.Master.MapScript(MapScriptRow); script = MapScriptId; }
        }
        maps[MapId] = new Last.Data.Master.Map(string.Format(MapRow, MapId, MapName, Group, bgm, Steps, EncounterGrid, script));
        gps[MapId] = new Last.Data.Master.Gps(string.Format(GpsRow, MapId));
        int points = AddPoints(mm);
        groups[MapId] = new Last.Data.Master.GpsPointGroup(string.Format(GpsGroupRow, MapId, points, points > 0 ? PointBase + 1 : 1));
        if (FfiMaps.On) FfiVehicles.AddRows();
        Plugin.L.LogInfo($"[WORLD] map {MapId} ({MapName}, group {Group}): bgm {maps[MapId].BgmId}, steps {maps[MapId].RequiredStepsMin}, encounter grid {maps[MapId].EncountAreaGridId}; gps row {MapId}");
        return true;
    }

    // A map point's icon shows once the place is visited: GpsPoint.IsTraverse = MapUIManager.GetGpsPointFlag(map_flag),
    // which reads the scenario flag space (ScenarioFlag1 index = map_flag; ScenarioFlag3 n is index 512 + n, probed).
    // FFI's map entry scripts set FFI's ScenarioFlag4 133-159 (map_flag 901-927 = 768 + n), which FfiFlags moves
    // to our ScenarioFlag3 n: so our points carry map_flag 512 + n, and FFI's own scripts mark places visited.
    private static int MapFlag(int ffi)
    {
        int n = ffi - 768;
        return n >= 128 && n < 192 ? 512 + n : 0;
    }

    // FFV caches gps row 1 for map 1001 during map setup (CacheGpsData(IMapAccessor, MapModel); it does not find our
    // row by map id), and the field minimap is built from whatever is cached then. FixGps re-caches later, which comes
    // too late whenever setup runs first (timing-dependent: seen with FFI's start equipment). Re-cache with our row
    // right after FFV's own call, before the minimap is built.
    internal static void PatchGpsCache()
    {
        var h = new HarmonyLib.Harmony("ffv.ff1mod.worldmap.gpscache");
        foreach (var m in typeof(Last.Map.MapUIManager).GetMethods())
            if (m.Name == nameof(Last.Map.MapUIManager.CacheGpsData) && m.GetParameters().Length == 2)
                h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(WorldMap).GetMethod(nameof(CachePost),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)));
    }

    private static void CachePost(Last.Map.MapUIManager __instance)
    {
        try
        {
            var g = __instance.GetGpsCommonData();
            if (g == null || g.MapId != MapId || g.GpsId == MapId) return;
            var gps = Last.Data.Master.MasterManager.Instance?.GetList<Last.Data.Master.Gps>();
            if (gps == null || !gps.ContainsKey(MapId)) return;
            int was = g.GpsId;
            __instance.CacheGpsData(MapId, g.MapSize.Width, g.MapSize.Height, MapId);
            Plugin.L.LogInfo($"[WORLD] gps cache for map {MapId}: row {was} -> {__instance.GetGpsCommonData()?.GpsId}");
        }
        catch (Exception e) { Plugin.L.LogWarning("[WORLD] gps cache: " + e.Message); }
    }

    // Adds FFI's world-map points and their areas (names into the message dictionary). Returns the count.
    private static int AddPoints(Last.Data.Master.MasterManager mm)
    {
        string file = Path.Combine(CacheSprites.CacheRoot, "gps", "World1", "points.json");
        if (!File.Exists(file)) { Plugin.L.LogWarning($"[WORLD] missing {file} (run the extractor): no map icons"); return 0; }
        var pts = mm.GetList<Last.Data.Master.GpsPoint>();
        var areas = mm.GetList<Last.Data.Master.Area>();
        var dict = MessageManager.Instance?.GetMessageDictionary();
        if (pts == null || areas == null || dict == null) return 0;
        int n = 0;
        var names = new List<string>();
        foreach (var p in JsonNode.Parse(File.ReadAllText(file))!.AsArray())
        {
            int Area(string k) => (int)p![k]! > 0 ? AreaBase + (int)p[k]! : 0;
            if (p!["area"] is JsonObject a)
            {
                int id = AreaBase + (int)a["id"]!;
                string key = $"MSG_FF1_AREA_{(int)a["id"]!:00}";
                if (!dict.ContainsKey(key)) dict.Add(key, (string)a["name"]!);
                if (!areas.ContainsKey(id)) areas.Add(id, new Last.Data.Master.Area($"{id},{(int)a["map_type"]!},{key}"));
                if ((int)p["area_id"]! > 0) names.Add((string)a["name"]!);
            }
            int pid = PointBase + (int)p["id"]!;
            pts[pid] = new Last.Data.Master.GpsPoint(
                $"{pid},{Area("area_id")},{Area("parent_area_id")},{(int)p["pos_x"]!},{(int)p["pos_y"]!},{(int)p["icon_type"]!},{MapFlag((int)p["map_flag"]!)},{(int)p["display_flag"]!}");
            n++;
        }
        Plugin.L.LogInfo($"[WORLD] map points: {n} ({string.Join(", ", names)})");
        return n;
    }

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Map", "World", "FFI",
            new ConfigDescription(
                "FFI = start on FFI's world map (map 1001, from ff1-cache/map, run the extractor) outside Corneria; " +
                "FFV's world map stays as it is. Towns, events and encounters stay out for now. FFV = stock start.",
                new AcceptableValueList<string>("FFV", "FFI")));
        SourceDir = cfg.Bind("Map", "SourceDir", "", "Test only: folder with world-map files in the ff1-cache/map layout. Empty = ff1-cache/map.");
        if (!On) return;
        try { IL2CPPChainloader.AddUnityComponent<WorldMap>(); }
        catch (Exception e) { Plugin.L.LogError("[WORLD] could not start: " + e); }
        try { PatchGpsCache(); }
        catch (Exception e) { Plugin.L.LogError("[WORLD] map menu patch failed: " + e); }
    }

    // Test only: [Map] SourceDir = another folder in the ff1-cache/map layout (e.g. FFV's own world map
    // files, to bisect a load problem). Empty = ff1-cache/map.
    internal static ConfigEntry<string> SourceDir;
    private static string CacheDir => string.IsNullOrEmpty(SourceDir?.Value) ? Path.Combine(CacheSprites.CacheRoot, "map") : SourceDir.Value;

    private readonly AssetWatch _watch = new();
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
            if (!_rows && FfiMusic.Ensure()) _rows = AddRows();
            FfiMaps.Tick(Il2CppSystem.Asset.AssetBundlePathMatch.Instance.originalData, CacheDir);
            if (!_resident) _resident = Resident();
            Buildings();
            FixGps();
            FfiMusic.Watch();
            FfiMusic.Keep();
            if (_rows) Opening.Ensure();
            Opening.Tick();
            if (FfiMaps.On) FfiSceneSkip.Tick();
            if (FfiMonsters.On) FfiEncounters.Tick();
            Canoe();
            // our own addresses: (re-)add if anything dropped them (e.g. a cache flush)
            int ours = _ours.Count + FfiMaps.Ours.Count;
            if (_watch.Changed(dic, ours))
            {
            foreach (var kv in _ours.Concat(FfiMaps.Ours))
            {
                if (!dic.ContainsKey(kv.Key)) dic.Add(kv.Key, kv.Value);
                else if (dic[kv.Key] == null || dic[kv.Key].Pointer != kv.Value.Pointer) dic[kv.Key] = kv.Value;
            }
            _watch.Checked(dic, ours);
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
        // package: named for the new map; no event entities / scripts except FFI's opening
        if (Opening.On)
        {
            _openingScript = Opening.Script(dir);
            _openingEntities = _openingScript != null ? Opening.Entities(dir) : null;
        }
        var pkg = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "package.json")))!;
        pkg["name"] = MapName;
        pkg["asset_group_name"] = Group;
        // tileset under FFV's name (wmap_chip_001): FFV's loader / tile builder may expect it
        pkg["texture"] = new JsonArray(new JsonObject { ["name"] = Tileset, ["asset"] = Tileset });
        var maps = pkg["map"]!.AsArray();
        for (int i = maps.Count - 1; i >= 0; i--)
        {
            var m = maps[i]!.AsObject();
            if ((string?)m["name"] != FfvMapName) { maps.RemoveAt(i); continue; }
            foreach (var key in m.Select(kv => kv.Key).ToList())
                if (m[key] is JsonValue v && v.TryGetValue<string>(out var str)) m[key] = str.Replace(FfvMapName, MapName);
            _ffiSets = m["entity"]!.AsArray().Select(e => (string)e!["name"]!).ToList();
            _ffiScripts = m["script"]!.AsArray().Select(e => (string)e!["name"]!).ToList();
            m["entity"] = new JsonArray();
            m["script"] = new JsonArray();
            // FFI's opening (Opening.cs): its script and the entity set it switches to at the end
            if (_openingScript != null)
            {
                m["script"] = new JsonArray(new JsonObject { ["name"] = "sc_e_0001", ["asset"] = $"{MapName}/sc_e_0001" });
                if (_openingEntities != null)
                    m["entity"] = new JsonArray(new JsonObject { ["name"] = "ev_e_0005", ["asset"] = $"{MapName}/ev_e_0005" });
            }
            // FFI's world events (FfiMaps.On): its entity sets and scripts, files added below
            if (FfiMaps.On)
            {
                var ents = m["entity"]!.AsArray();
                foreach (var n in _ffiSets) if (!ents.Any(e => (string?)e!["name"] == n)) ents.Add(new JsonObject { ["name"] = n, ["asset"] = $"{MapName}/{n}" });
                var scs = m["script"]!.AsArray();
                foreach (var n in _ffiScripts)
                    if (FfiScripts.Allowed(n) && !scs.Any(e => (string?)e!["name"] == n)) scs.Add(new JsonObject { ["name"] = n, ["asset"] = $"{MapName}/{n}" });
            }
        }
        AddText(Root + "Map_10010/package", pkg.ToJsonString());

        var extra = new List<string>();
        if (_openingScript != null) { AddText($"{Root}Map_10010/Map_10010/sc_e_0001", _openingScript); extra.Add("sc_e_0001"); }
        if (_openingEntities != null) { AddText($"{Root}Map_10010/Map_10010/ev_e_0005", _openingEntities); extra.Add("ev_e_0005"); }
        if (FfiMaps.On) WorldEvents(dir, extra);
        var bridge = FindArea(File.ReadAllText(Path.Combine(dir, "Map_10010", "entity_default.json")), "橋");
        foreach (var name in Json)
        {
            string file = Path.Combine(dir, "Map_10010", name + ".json");
            if (!File.Exists(file)) { Plugin.L.LogWarning($"[WORLD] missing {file}"); return false; }
            string text = File.ReadAllText(file);
            if (name == "entity_default") text = TrimEntities(text);
            if (name == "entity_default" && FfiMaps.On)
            {
                text = FfiVehicles.RemapTargets(text, out int remapped);
                Plugin.L.LogInfo($"[VEHICLES] world objects: {remapped} vehicle id lists in FFV's ids");
            }
            // the bridge: built only without FFI's story; with it, FFI's own state (unbuilt until ScenarioFlag1 6, then
            // sc_map_10010 cues its tile animation and ev_e_0006+ show the drawbridge object; issue #7)
            if (name == "tilemap") text = FarToOwnGroup(FfiMaps.On ? RenameTileset(text) : FinalFrames(RenameTileset(text), bridge, "bridge"));
            if (name == "transportation") { _transport = text; text = FfiMaps.On ? FfiVehicles.Transport(text, false) : PadTransportation(text); }
            if (name == "encount_grid") text = EncounterCells(text);
            if (name == "attribute" && FfiMaps.On) text = FfiVehicles.Attributes(text);
            AddText($"{Root}Map_10010/Map_10010/{name}", text);
        }

        // tileset: FFI ships it as Map_10010.png; registered under FFV's tileset name (wmap_chip_001)
        var tex = LoadTexture(Path.Combine(dir, "Map_10010.png"), "Map_10010");
        if (tex == null) { Plugin.L.LogWarning("[WORLD] missing tileset Map_10010.png"); return false; }
        tex.name = Tileset;
        _staged[Root + "Map_10010/" + Tileset] = tex;

        if (!MirrorGroup(pm, FfvGroup, Group, k => k.Replace(FfvMapName, MapName),
                a => a.Replace($"/Map/{FfvMapName}/", $"/Map/{Folder}/").Replace(FfvMapName, MapName))) return false;
        // files FFV's world map has no entry for (the opening's script / entity set): keys of their own
        foreach (var name in extra)
        {
            string key = $"{MapName}/{name}", address = $"{Root}{Folder}/{MapName}/{name}";
            if (!pm[Group].ContainsKey(key)) pm[Group].Add(key, address);
            Plugin.L.LogInfo($"[WORLD] {Group}[{key}] = {address} (added)");
        }

        // far-BG water textures (FFV loads them as Sprites; the shader scrolls them: Repeat wrap)
        foreach (var name in Far)
        {
            var t = LoadTexture(Path.Combine(CacheDir, "Map_Far", FfvFarGroup, name + ".png"), name);
            if (t == null) { Plugin.L.LogWarning($"[WORLD] missing far texture {name}"); continue; }
            t.wrapMode = TextureWrapMode.Repeat;
            var sp = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            sp.name = name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            _staged[$"{Root}Map_Far/{FfvFarGroup}/{name}"] = sp;
        }
        if (!MirrorGroup(pm, FfvFarGroup, FarGroup, k => k, a => a.Replace($"/{FfvFarGroup}/", $"/{FarGroup}/"), shareRest: true)) return false;

        // minimap (GPS) images: FFI's first map-1 row also uses variant 1
        foreach (var name in new[] { "gps_screen_1", "gps_overlay_1" })
        {
            var t = LoadTexture(Path.Combine(CacheSprites.CacheRoot, "gps", "World1", name + ".png"), name);
            if (t == null) { Plugin.L.LogWarning($"[WORLD] missing gps {name} (run the extractor)"); continue; }
            t.filterMode = FilterMode.Bilinear;
            var sp = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
            sp.name = name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            _staged[$"Assets/GameAssets/Serial/Res/World/Gps/World1/{name}"] = sp;
        }
        if (!MirrorGroup(pm, FfvGpsGroup, GpsGroup, k => k, a => a.Replace("/Gps/World1/", "/Gps/World1_ff1/"), shareRest: true)) return false;
        Plugin.L.LogInfo($"[WORLD] FFI world map ready: {_ours.Count} addresses, {_buildings.Count} buildings");
        return true;
    }

    // Our files were staged under FFV-style addresses. For each entry of FFV's path-table group whose address
    // we staged, adds the renamed key / address to our own group and our object at the renamed address.
    private bool MirrorGroup(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm,
        string ffvGroup, string group, Func<string, string> renameKey, Func<string, string> rename, bool shareRest = false)
    {
        if (!pm.ContainsKey(ffvGroup)) { Plugin.L.LogWarning($"[WORLD] path table has no {ffvGroup}"); return false; }
        var ours = pm.ContainsKey(group) ? pm[group] : new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
        var used = new HashSet<string>();
        foreach (var kv in pm[ffvGroup])
        {
            if (!_staged.TryGetValue(kv.Value, out var obj))
            {
                // shareRest: entries we do not replace point at FFV's own asset (shared, unchanged)
                if (shareRest && !ours.ContainsKey(renameKey(kv.Key))) ours.Add(renameKey(kv.Key), kv.Value);
                continue;
            }
            string key = renameKey(kv.Key), address = rename(kv.Value);
            if (!ours.ContainsKey(key)) ours.Add(key, address);
            _ours[address] = obj;
            used.Add(kv.Value);
            Plugin.L.LogInfo($"[WORLD] {group}[{key}] = {address}   (FFV: {ffvGroup}[{kv.Key}])");
        }
        foreach (var kv in _staged)
            if (!used.Contains(kv.Key))
            {
                Plugin.L.LogWarning($"[WORLD] {kv.Key}: not in FFV's {ffvGroup}; added at {rename(kv.Key)} only");
                _ours[rename(kv.Key)] = kv.Value;
            }
        if (!pm.ContainsKey(group)) pm.Add(group, ours);
        _staged.Clear();
        return true;
    }

    // FFI's canoe opens the rivers: the world's transportation layers are swapped when FFI's canoe flag changes
    // (FfiVehicles), and FFV reads them at the next world-map load
    private string? _transport;
    private bool? _canoe;
    private float _canoeAt;
    private void Canoe()
    {
        if (_transport == null || !FfiMaps.On || Time.unscaledTime < _canoeAt) return;
        _canoeAt = Time.unscaledTime + 1f;
        bool on = FfiVehicles.HasCanoe();
        if (_canoe == on) return;
        bool first = _canoe == null;
        _canoe = on;
        if (first && !on) return;                                   // the built layers are the canoe-less ones
        string? addr = null;
        foreach (var k in _ours.Keys) if (k.EndsWith("/Map_10010/transportation") || (k.Contains("Map_10010") && k.EndsWith("/transportation"))) addr = k;
        if (addr == null) { Plugin.L.LogWarning("[VEHICLES] no world transportation address"); return; }
        var ta = new TextAsset(FfiVehicles.Transport(_transport, on)) { name = "transportation" };
        ta.hideFlags = HideFlags.HideAndDontSave;
        _ours[addr] = ta;
        _watch.Reset();
        Plugin.L.LogInfo($"[VEHICLES] canoe {(on ? "owned" : "not owned")}: world transportation {addr} replaced");
    }

    private void AddText(string address, string text)
    {
        var ta = new TextAsset(text) { name = address.Substring(address.LastIndexOf('/') + 1) };
        ta.hideFlags = HideFlags.HideAndDontSave;
        _staged[address] = ta;
    }

    // Object types dropped from FFI's default entities for now:
    //   3 map change (town / dungeon entrances; FFI map ids),
    //   11 screen / effect entities (FFI effect ids).
    // Kept: 5 buildings (asset id set to FFV's 244, see FfvBuildingAsset; Buildings() swaps in FFI's sprite),
    //   0 entry points, 1 tile-animation areas (bridge, canal, rotting earth: without them those tiles
    // cycle through all frames), 19 building collisions, 20 teleport points.
    private static readonly HashSet<int> Dropped = new() { 3, 11 };
    // FFI building objects: mapobject asset id -> sprite bundle (FFI mapobject 163..168, 194).
    private static readonly Dictionary<int, string> BuildingBundle = new()
    {
        [163] = "mo_ff1_b030_c00", [164] = "mo_ff1_b031_c00", [165] = "mo_ff1_b032_c00",
        [166] = "mo_ff1_b033_c00", [167] = "mo_ff1_b034_c00", [168] = "mo_ff1_b035_c00",
        [194] = "mo_ff1_b036_c00",                                               // Corneria's drawbridge (ev_e_0006+)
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

    private static int EntityId(JsonNode o)
    {
        if (o["properties"] is JsonArray props)
            foreach (var p in props)
                if ((string?)p?["name"] == "entity_id") return (int)p!["value"]!;
        return -1;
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
        bool missing = !_buildingsLogged;
        foreach (var b in _buildings) if (b.Entity == null) missing = true;
        var all = new List<FieldMapObjectDefault>();
        var list = missing ? Field.Controller?.entityList : null;
        for (int i = 0; list != null && i < list.Count; i++)
            if (list[i]?.TryCast<FieldMapObjectDefault>() is { } o && o != null && o.gameObject.activeInHierarchy) all.Add(o);
        if (missing && all.Count == 0) return;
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

    // Each tile's encounter cell number (FFI's 100..): with FFI monsters on, + 1000 so it names FFI's
    // encounter areas under their new ids (encount_area_grid_number 1100.., FfiMonsters); otherwise left
    // alone (encounters are off then: steps 30000).
    private static string EncounterCells(string json)
    {
        if (!FfiMonsters.On) return json;
        var root = JsonNode.Parse(json)!;
        int n = 0, u = 0;
        // "cells": the number per tile; "unique_grid_number": the numbers used (FFV builds its tables from it)
        foreach (var (key, count) in new[] { ("cells", 0), ("unique_grid_number", 1) })
        {
            var arr = root[key]?.AsArray();
            if (arr == null) continue;
            for (int i = 0; i < arr.Count; i++)
                if (int.TryParse(arr[i]!.GetValue<string>(), out int v) && v > 0)
                {
                    arr[i] = (v + 500).ToString();
                    if (count == 0) n++; else u++;
                }
        }
        Plugin.L.LogInfo($"[WORLD] encount_grid: {n} cells, {u} area numbers moved to FFI's encounter areas (+1000)");
        return root.ToJsonString();
    }

    // FFI's world entity sets (trimmed like entity_default, vehicle ids remapped) and scripts (FfiScripts.Remap)
    private static List<string> _ffiSets = new(), _ffiScripts = new();
    private void WorldEvents(string dir, List<string> extra)
    {
        int sets = 0, scripts = 0;
        foreach (var n in _ffiSets)
        {
            if (n == "ev_e_0005" && _openingEntities != null) continue;           // the opening's own (Opening)
            string file = Path.Combine(dir, "Map_10010", n + ".json");
            if (!File.Exists(file)) { Plugin.L.LogWarning($"[WORLD] missing {file}"); continue; }
            AddText($"{Root}Map_10010/Map_10010/{n}", FfiVehicles.RemapTargets(TrimEntities(File.ReadAllText(file), set: true), out _));
            if (!extra.Contains(n)) extra.Add(n);
            sets++;
        }
        foreach (var n in _ffiScripts)
        {
            if (n == "sc_e_0001" || !FfiScripts.Allowed(n)) continue;                // the opening: Opening
            string file = Path.Combine(dir, "Map_10010", n + ".json");
            if (!File.Exists(file)) { Plugin.L.LogWarning($"[WORLD] missing {file}"); continue; }
            try { AddText($"{Root}Map_10010/Map_10010/{n}", FfiScripts.Remap(File.ReadAllText(file), n)); }
            catch (Exception e) { Plugin.L.LogWarning($"[SCRIPTS] world: {n} left out ({e.Message})"); continue; }
            if (!extra.Contains(n)) extra.Add(n);
            scripts++;
        }
        Plugin.L.LogInfo($"[WORLD] FFI's world events: {sets} entity sets, {scripts} scripts (entry script map_script {MapScriptId})");
    }

    // set: one of FFI's entity sets (ev_e_*): its triggers, people / props and effects as the towns' (FfiMaps)
    private static string TrimEntities(string json, bool set = false)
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
                    if (set && (type == FfiMaps.Trigger || type == FfiMaps.Person || type == FfiMaps.Animated || type == FfiMaps.Effect))
                    {
                        if (FfiMaps.WorldObject(objs[i]!, type)) kept++; else { objs.RemoveAt(i); dropped++; }
                        continue;
                    }
                    // FFI's opening needs its crystal effect (screen effect entity 144, FFI mapobject 184)
                    if (type == 11 && Opening.On && EntityId(objs[i]!) == Opening.CrystalEntity && FfiEffect.Load())
                    {
                        SetAssetId(objs[i]!, FfiEffect.MapObject);
                        kept++;
                        continue;
                    }
                    // entrances: into FFI's towns and dungeons when they are loaded (FfiMaps)
                    if (type == FfiMaps.MapChange && FfiMaps.On) { FfiMaps.Retarget(objs[i]!); kept++; continue; }
                    if (Dropped.Contains(type)) { objs.RemoveAt(i); dropped++; continue; }
                    if (type == 5) { RecordBuilding(objs[i]!); SetAssetId(objs[i]!, FfvBuildingAsset); }
                    kept++;
                }
            }
        }
        if (root["layers"] is JsonArray top) Walk(top);
        Plugin.L.LogInfo($"[WORLD] {(set ? "entity set" : "entity_default")}: kept {kept}, dropped {dropped}");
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

    // Points the tilemap's far-background layer at our far group (tex_asset_group and texture paths).
    private static string FarToOwnGroup(string json)
    {
        var root = JsonNode.Parse(json)!;
        int n = 0;
        foreach (var l in root["layers"]!.AsArray())
            if (l?["properties"] is JsonArray props)
                foreach (var p in props)
                {
                    var name = (string?)p?["name"];
                    if ((name == "tex_asset_group" || name == "textures") && p!["value"] is JsonValue v && v.TryGetValue<string>(out var str) && str.Contains(FfvFarGroup))
                    {
                        p["value"] = str.Replace(FfvFarGroup, FarGroup);
                        n++;
                    }
                }
        Plugin.L.LogInfo($"[WORLD] tilemap: far background -> {FarGroup} ({n} properties)");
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
