using System;
using System.Linq;
using System.Text.Json.Nodes;

namespace FFV.FF1Mod;

// FFI's vehicles on FFV's transportation system (docs/PLAN-PHASE6.md stage 4), FFI mode only.
//
// World map layers: each Transportation layer of a map is one transportation group's 0/1 mask (1 = blocked), and
// FFV's engine takes layer n for group n. FFI's world has 4 layers (1 walk, 2 canoe, 3 airship, 4 ship); FFV has
// 7 groups (1 walk, 2 ship, 3 boko / yellow chocobo, 4 low flight, 5 black chocobo, 6 airship, 7 submarine).
// Transport builds FFV's 7 from FFI's: 1 = walk (with FFI's canoe: river tiles too), 2 = ship, 6 = airship,
// 3 = walk (no chocobos in FFI), the rest all blocked.
//
// Getting a vehicle: FFI's scripts call 船の入手 (ship) and 飛行船の入手 (airship); FFI's code then puts the vehicle
// at a fixed spot. Remap turns those calls into FFV's SetVehicle (transportation id, map, x, y, layer, direction),
// at the spots FFI uses: the sea by Pravoka's dock and the desert where the airship rises (sc_e_0025_2).
// The canoe is FFI's ScenarioFlag1 22, set by its own script (sc_e_0022); カヌーの入手 is a no-op (FfiSysCalls).
internal static class FfiVehicles
{
    // FFI's ship and airship: copies of FFV's ship (2) and airship (7) rows with FFI's landing groups (the ship
    // lands only on a dock, attribute 1 (served as Dock) or 10; the airship only on plains, 4) and release flags of their own
    // (kTreasureFlag1 922, 923; FFV's vehicles use 900-919) and FFI's music (bgm 1004 ship, 1076 airship: FfiMusic). No takeoff / landing scripts, as in FFI's rows: FFV's
    // are its own events (ship start_takeoff 64 = sc_e_0024, airship end_landing 1131 = sc_airship_to_ship), which
    // FFI mode does not serve; the ship stuck at transport -1 when boarding with 64)
    internal const int Ship = 1004, Airship = 1003;
    private const int CanoeFlag = 22;                          // FFI ScenarioFlag1
    private static readonly string[] TransportRows =
    {
        //id, group, landing, asset, release_flag, bgm, se, type, encounter, message, start_takeoff, end_landing, start_landing, transition_inboard, up_script, down_script, confirm_landing_foot_id
        "1003,6,1001,14,922,1076,941,3,0,MSG_MAP_NAME_02,0,0,0,0,0,0,16",
        "1004,2,1002,6,923,1004,0,2,1,MSG_MAP_NAME_13,0,0,0,0,0,0,0",
    };
    private static readonly string[] LandingRows =                  // FFI's landing_group 1 and 2
    {
        "1001,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0",
        "1002,1,0,0,0,0,1,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0",   // + Dock (6)
    };

    // The world's walking layer: the party walks at z 149 (Unity layer 11, UpperLayer) on FFI's world map, as on
    // FFV's. SetVehicle stores the vehicle at the z of the layer the party is on when it runs: FFI grants its ship in
    // Pravoka (z 249 there), and on the world map the ship then stands on a layer the party is not on, where the
    // interactive-target search never offers it (no boarding). Seen with [AutoTest] Vehicle: z 249 -> not
    // searched, z 149 -> searched.
    private const float WorldZ = 149f;

    internal static void Patch()
    {
        var h = new HarmonyLib.Harmony(Plugin.Guid + ".vehicles");
        var m = HarmonyLib.AccessTools.Method(typeof(Last.Interpreter.Instructions.External.Vehicle), "SetVehicle");
        if (m == null) { Plugin.L.LogWarning("[VEHICLES] SetVehicle instruction not found: vehicles keep the script's layer"); return; }
        h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(FfiVehicles), nameof(SetVehiclePost)));
    }

    private static void SetVehiclePost() => OnWorldLayer();

    // FFI's vehicles on the world map: onto the walking layer; on the world map itself the vehicle entities reload
    internal static void OnWorldLayer()
    {
        try
        {
            var ud = Last.Management.UserDataManager.Instance();
            bool moved = false;
            foreach (var v in ud.OwnedTransportationList)
            {
                if (v == null || (v.Id != Ship && v.Id != Airship) || v.MapId != WorldMap.MapId) continue;
                var p = v.Position;
                if (p.z == WorldZ) continue;
                v.Position = new UnityEngine.Vector3(p.x, p.y, WorldZ);
                moved = true;
                Plugin.L.LogInfo($"[VEHICLES] vehicle {v.Id} at ({p.x}, {p.y}): z {p.z} -> {WorldZ} (the world's walking layer)");
            }
            if (moved && ud.CurrentMapId == WorldMap.MapId)
                UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController?.TransportationDownloadData(false);
        }
        catch (System.Exception e) { Plugin.L.LogWarning($"[VEHICLES] layer: {e.Message}"); }
    }

    // FFI's docks (world attribute 1) as attribute 6. Leaving the ship is a step onto a cell the walker may stand
    // on by FFV's transportation_group 1, which has no attribute 1 (FFI's walk group has); 6 is walkable there,
    // not sailable (group 2), unused on FFI's world, and FFV's foot_information gives it what 1 had (5 steps,
    // background 1). Landing group 1002 lists 6 with FFI's 1 and 10; FFV's rows stay as they are. Without it the
    // ship could not land at a dock (tested: with 1 walkable it lands and the party walks into Pravoka).
    internal const int Dock = 6;
    internal static string Attributes(string json)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        int n = 0;
        foreach (var layer in root["layers"]!.AsArray())
        {
            if (layer?["data"] is not JsonArray data) continue;
            for (int i = 0; i < data.Count; i++)
                if ((int)data[i]! == 1) { data[i] = Dock; n++; }
        }
        if (root["layers"]![0]?["data"] is JsonArray first && root["layers"]![0]?["width"] is JsonNode w)
        {
            _width = (int)w;
            _cells = new int[first.Count];
            for (int i = 0; i < _cells.Length; i++) _cells[i] = (int)first[i]!;
        }
        Plugin.L.LogInfo($"[VEHICLES] world attributes: {n} dock cells 1 -> {Dock}");
        return root.ToJsonString();
    }

    // world-map tile of an entity's localPosition (the owned-vehicle list and FFI's attribute rows use tiles)
    internal static (int x, int y) Tile(UnityEngine.Vector3 pos) =>
        ((int)Math.Floor((pos.x + 2048f) / 16f), (int)Math.Floor((2048f - (pos.y + 6f)) / 16f));

    // the vehicle (ours: Ship / Airship) parked at a world-map entity's position, else 0 (FieldSprites)
    internal static int ParkedAt(UnityEngine.Vector3 pos)
    {
        var (x, y) = Tile(pos);
        try
        {
            foreach (var v in Last.Management.UserDataManager.Instance().OwnedTransportationList)
            {
                if (v == null || (v.Id != Ship && v.Id != Airship) || v.MapId != WorldMap.MapId) continue;
                if (Math.Abs((int)v.Position.x - x) <= 1 && Math.Abs((int)v.Position.y - y) <= 1) return v.Id;
            }
        }
        catch { }
        return 0;
    }

    // FFI's world attributes as served (rows top-down), for OnRiver
    private static int[] _cells;
    private static int _width;

    // true when a world-map position (the player's localPosition) is on one of FFI's river cells (attributes
    // 10-12: FFI's canoe group, transportation_group 2): the party is in the canoe there (FieldSprites)
    internal static bool OnRiver(UnityEngine.Vector3 pos)
    {
        if (_cells == null || _width <= 0) return false;
        var (x, y) = Tile(pos);
        if (x < 0 || y < 0 || x >= _width) return false;
        int i = y * _width + x;
        return i < _cells.Length && _cells[i] >= 10 && _cells[i] <= 12;
    }

    // FFI's vehicle ids in its world objects (target_transportation_ids: who a collision or event object applies to;
    // talk_target_transportation_ids: who may talk to it) -> ours: 1 walk, 2 canoe (walking here: 1), 3 airship
    // (1003), 4 ship (1004). Unmapped, FFI's 2 / 3 / 4 would name FFV's ship / boko / low flight.
    internal static string RemapTargets(string json, out int changed)
    {
        var root = JsonNode.Parse(json)!;
        int n = 0;
        void Walk(JsonNode? x)
        {
            if (x is JsonArray arr) { foreach (var c in arr) Walk(c); return; }
            if (x is not JsonObject o) return;
            if (o["properties"] is JsonArray props)
                foreach (var p in props)
                {
                    string? name = (string?)p?["name"];
                    if (name != "target_transportation_ids" && name != "talk_target_transportation_ids") continue;
                    string v = (string?)p!["value"] ?? "";
                    if (v.Length == 0) continue;
                    var ids = v.Split(',').Select(t => int.TryParse(t.Trim(), out int i) ? i switch { 2 => 1, 3 => Airship, 4 => Ship, _ => i } : -1)
                        .Where(i => i >= 0).Distinct();
                    string nv = string.Join(",", ids);
                    if (nv != v) { p["value"] = nv; n++; }
                }
            foreach (var kv in o.ToList()) if (kv.Key != "properties") Walk(kv.Value);
        }
        Walk(root);
        changed = n;
        return n == 0 ? json : root.ToJsonString();
    }

    internal static void AddRows()
    {
        var mm = Last.Data.Master.MasterManager.Instance;
        var t = mm.GetList<Last.Data.Master.Transportation>();
        var lg = mm.GetList<Last.Data.Master.LandingGroup>();
        foreach (var l in TransportRows) { int id = int.Parse(l.Substring(0, l.IndexOf(','))); if (!t.ContainsKey(id)) t[id] = new Last.Data.Master.Transportation(l); }
        foreach (var l in LandingRows) { int id = int.Parse(l.Substring(0, l.IndexOf(','))); if (!lg.ContainsKey(id)) lg[id] = new Last.Data.Master.LandingGroup(l); }
        Plugin.L.LogInfo($"[VEHICLES] rows: transportation {Airship} (airship), {Ship} (ship); landing_group 1001, 1002 (FFI's)");
    }

    // SetVehicle operands for an FFI vehicle call, or null
    internal static int[]? SetVehicle(string call) => call switch
    {
        "船の入手" => new[] { Ship, WorldMap.MapId, 203, 146, 0, 2, 0, 0 },
        "飛行船の入手" => new[] { Airship, WorldMap.MapId, 212, 230, 0, 2, 0, 0 },
        _ => null,
    };

    internal static bool HasCanoe()
    {
        var to = FfiFlags.Map("ScenarioFlag1", CanoeFlag);
        var ds = Last.Interpreter.DataStorage.instance;
        if (to == null || ds == null) return false;
        var c = System.Enum.Parse<Last.Interpreter.DataStorage.Category>("k" + to.Value.Category);
        return ds.Get(c, to.Value.Index) != 0;
    }

    // FFV's 7 group layers from FFI's 4
    internal static string Transport(string json, bool canoe)
    {
        var root = JsonNode.Parse(json)!;
        var ffi = root["layers"]!.AsArray();
        if (ffi.Count != 4) { Plugin.L.LogWarning($"[VEHICLES] world transportation has {ffi.Count} layers, not 4; left as is"); return json; }
        int[] Data(int i) { var d = ffi[i]!["data"]!.AsArray(); var a = new int[d.Count]; for (int k = 0; k < a.Length; k++) a[k] = (int)d[k]!; return a; }
        int[] walk = Data(0), river = Data(1), air = Data(2), ship = Data(3);
        int n = walk.Length;
        if (canoe) { var w = new int[n]; for (int k = 0; k < n; k++) w[k] = walk[k] & river[k]; walk = w; }
        var blocked = new int[n]; for (int k = 0; k < n; k++) blocked[k] = 1;
        int[][] groups = { walk, ship, walk, blocked, blocked, air, blocked };
        var layers = new JsonArray();
        for (int g = 0; g < groups.Length; g++)
        {
            var l = JsonNode.Parse(ffi[0]!.ToJsonString())!;
            l["id"] = g + 1;
            l["name"] = $"Transportation{g + 1:00}";
            var d = new JsonArray(); foreach (int v in groups[g]) d.Add(v);
            l["data"] = d;
            layers.Add(l);
        }
        root["layers"] = layers;
        Plugin.L.LogInfo($"[VEHICLES] world transportation: FFI's 4 layers as FFV's 7 groups (walk, ship, -, -, -, airship, -){(canoe ? ", rivers open (canoe)" : "")}");
        return root.ToJsonString();
    }

    // test (AutoTest Vehicle "id:x:y"): that vehicle on the world map at tile (x, y), on the walking layer; the
    // field reloads its vehicles (FfiMaps' test tick, once the start map is up)
    // On the world map the vehicle is put 3 s after arrival (TestTick): the world's entry script (sc_map_10010) sets
    // its entity set after the map loads and that drops a vehicle registered earlier. Both ways set the owned-vehicle
    // entry and reload the field's vehicles, as leaving a town does.
    private static string _putSpec;
    private static float _putAt;
    internal static void TestPut(string spec, int map)
    {
        if (spec.Length == 0) return;
        bool world = false;
        try { world = Last.Management.UserDataManager.Instance().CurrentMapId == WorldMap.MapId; } catch { }
        if (world) { _putSpec = spec; _putAt = UnityEngine.Time.unscaledTime + 3f; return; }
        Put(spec);
    }

    private static void Put(string spec)
    {
        var p = spec.Split(':');
        if (p.Length != 3 || !int.TryParse(p[0], out int id) || !int.TryParse(p[1], out int x) || !int.TryParse(p[2], out int y)) return;
        var ud = Last.Management.UserDataManager.Instance();
        Last.Data.User.OwnedTransportationData? v = null;
        foreach (var t in ud.OwnedTransportationList) if (t != null && t.Id == id) v = t;
        if (v == null) { Plugin.L.LogWarning($"[VEHICLES] test: no owned-vehicle entry {id}"); return; }
        v.MapId = WorldMap.MapId; v.Position = new UnityEngine.Vector3(x, y, WorldZ); v.SetDataStorageFlag(true);
        UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController?.TransportationDownloadData(false);
        Plugin.L.LogInfo($"[VEHICLES] test: vehicle {id} put at ({x}, {y}) on map {WorldMap.MapId}");
    }

    // test: on each arrival on the world map, the vehicle entities there (position with z, the observer's filter)
    private static int _lastMap = -1;
    private static float _dumpAt;
    internal static void TestTick()
    {
        if (_putSpec != null && UnityEngine.Time.unscaledTime >= _putAt) { var sp = _putSpec; _putSpec = null; Put(sp); }
        int cm = -1; try { cm = Last.Management.UserDataManager.Instance().CurrentMapId; } catch { }
        if (cm != _lastMap) { _lastMap = cm; if (cm == WorldMap.MapId) _dumpAt = UnityEngine.Time.unscaledTime + 2f; }
        if (_dumpAt == 0 || UnityEngine.Time.unscaledTime < _dumpAt) return;
        _dumpAt = 0;
        foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEntity>())
        {
            var tr = e?.Property?.TryCast<Last.Map.PropertyTransportation>();
            if (tr == null || !e!.gameObject.name.StartsWith("Resident") || e.transform.localPosition.x > 10000) continue;
            Plugin.L.LogInfo($"[VEHICLES] test: vehicle entity at {e.transform.localPosition}, walking can board {tr.IsTalkTargetTransportation(1)}");
        }
    }
}
