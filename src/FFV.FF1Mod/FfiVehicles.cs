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
    // lands only on a dock, attribute 1 or 10; the airship only on plains, 4) and release flags of their own
    // (kTreasureFlag1 922, 923; FFV's vehicles use 900-919)
    internal const int Ship = 1004, Airship = 1003;
    private const int CanoeFlag = 22;                          // FFI ScenarioFlag1
    private static readonly string[] TransportRows =
    {
        //id, group, landing, asset, release_flag, bgm, se, type, encounter, message, start_takeoff, end_landing, start_landing, transition_inboard, up_script, down_script, confirm_landing_foot_id
        "1003,6,1001,14,922,45,941,3,0,MSG_MAP_NAME_02,0,1131,0,0,0,0,16",
        "1004,2,1002,6,923,0,0,2,1,MSG_MAP_NAME_13,64,0,0,0,0,0,0",
    };
    private static readonly string[] LandingRows =                  // FFI's landing_group 1 and 2
    {
        "1001,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0",
        "1002,1,0,0,0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0",
    };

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

    // test (AutoTest Vehicle "id:x:y"): that vehicle on this map at tile (x, y), then the field reloads its vehicles
    private static int _rideId, _rideX, _rideY;
    private static float _rideWait;
    internal static void TestPut(string spec, int map)
    {
        var p = spec.Split(':');
        if (p.Length == 4 && p[3] == "ride") { int.TryParse(p[0], out _rideId); int.TryParse(p[1], out _rideX); int.TryParse(p[2], out _rideY); p = p[..3]; }
        if (p.Length != 3 || !int.TryParse(p[0], out int id) || !int.TryParse(p[1], out int x) || !int.TryParse(p[2], out int y)) return;
        var ud = Last.Management.UserDataManager.Instance();
        Last.Data.User.OwnedTransportationData? v = null;
        foreach (var t in ud.OwnedTransportationList) if (t != null && t.Id == id) v = t;
        if (v == null) { Plugin.L.LogWarning($"[VEHICLES] test: no owned-vehicle entry {id}"); return; }
        map = WorldMap.MapId;                                     // vehicles live on the world map
        v.MapId = map; v.Position = new UnityEngine.Vector3(x, y, 0); v.SetDataStorageFlag(true);
        var fc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
        fc?.TransportationDownloadData(false);
        Plugin.L.LogInfo($"[VEHICLES] test: vehicle {id} put at ({x}, {y}) on map {map}");
    }

    // test: with "id:x:y:ride", once the party stands west of the vehicle on the world map, board it through
    // FieldController.ChangeTransportation (FfiMaps' test tick)
    internal static void TestRide()
    {
        if (_rideId == 0) return;
        var player = UnityEngine.Object.FindObjectOfType<Last.Entity.Field.FieldPlayer>();
        var fc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
        if (player == null || fc == null || Last.Management.UserDataManager.Instance().CurrentMapId != WorldMap.MapId) return;
        var pos = player.GetEntityPosition();
        int tx = (int)System.Math.Floor((pos.x + 2048) / 16), ty = (int)System.Math.Floor((2048 - (pos.y + 6)) / 16);
        if (tx != _rideX - 1 || ty != _rideY) return;
        if (_rideWait == 0) { _rideWait = UnityEngine.Time.unscaledTime + 0.5f; return; }   // facing it, still
        if (UnityEngine.Time.unscaledTime < _rideWait) return;
        int id = _rideId; _rideId = 0;
        var tp = player.transform.localPosition;
        player.transform.localPosition = new UnityEngine.Vector3(tp.x + 16, tp.y, tp.z);      // onto the ship's tile
        fc.ChangeTransportation(id, true, false, Last.Map.ViewType.Normal);
        var cur = fc.Last_Map_IEntityAccessor_GetCurrentTransportation();
        if (cur != null) player.GetOn(cur.type, 1f, false);
        Plugin.L.LogInfo($"[VEHICLES] test: moved to ({tx + 1}, {ty}), ChangeTransportation({id}); current transport id {cur?.id}; player at {player.GetEntityPosition()}");
    }
}
