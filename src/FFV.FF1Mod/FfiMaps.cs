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
    // 6 people: FFI's sprite (mapobject 1000 + FFI id, FfiMapObjects) and plain message (MSG_FF1_*, FFI's story
    // text); their scripts (talk events) wait for 6.3, so people who talk through a script are silent for now.
    internal const int Person = 6;
    // 17 shopkeepers: as people, with their product group (1000 + FFI's, FfiItemRows.Product) and FFI's greeting
    internal const int Shopkeeper = 17;
    // 7 chests: contents from FfiItemRows.Chests (our rows, gil on FFV's scale, the FFV-only pieces in their gil
    // chests); FFI's treasure flag n -> TreasureFlagBase + n (FFV's chests use flags 0..260 of kTreasureFlag1,
    // which holds 1024 (index 1024 throws, and the map load hangs); FFI's use 0..243 and 501..512 -> 300..812).
    // Their scripts (47 chests, FFI events) wait for 6.3.
    internal const int Chest = 7, TreasureFlagBase = 300;
    private static Dictionary<(string, int), (int Content, int Count, bool Gil)> _chests;
    // default-entity object types kept for now: 0 entry points, 1 tile-animation areas, 3 map changes (target
    // moved to our map id, Retarget), 19 collisions, 20 teleport points. Dropped until their sprites / ids are
    // mapped (5.2): 2 forced battles.
    // 4 layer changes (stairs, bridges), 8 door triggers (open the linked tile animation; FFI's door sound 9 is
    // FFV's se 9 too), 13 NPC move areas, 16 talk-over-counter relays, 18 minimap icons, 22 route ignores: none
    // carries a script or an FFI-only id.
    private static readonly HashSet<int> Kept = new() { 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 13, 16, 17, 18, 19, 20, 22 };
    // 2 event triggers (forced battles, warps, holes, story events: 60 in FFI): kept with their script (stage 3)
    internal const int Trigger = 2;
    // 10 animated objects / 11 effects (torches, light shafts, warp glows): kept when they have no script and
    // their look is there (FfiMapObjects.Row: FFI's bundle, or FFV's row for the effects FFV ships)
    internal const int Animated = 10, Effect = 11;
    // 5 inspected spots (wells, signs: no sprite, a plain message; 64 in FFI): kept with FFI's text. The others
    // (FFI's warp tiles with a script, the world map's castle models) are left out (InspectEntity).
    internal const int Inspect = 5;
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
        if (!_built) { _built = true; FfiMapObjects.Load(pm); Build(pm, cacheDir); }
        if (!_rows) _rows = AddRows();
        FfiMapObjects.Tick();
        FfiSysCalls.Ensure();
        FfiRoofs.Tick();
        if (_rows) Messages();
        FfiSpeakers.Tick();
        FfiEffectShaders.Tick();
        FfiLoadingIcon.Tick();
        if (AutoTest.On) { TestChests(); FfiFlags.TestLog(); TestScript(); FfiVehicles.TestTick(); }
    }

    // test only: AutoTest Flags (set once the map is in) and RunScript (4 s after the start map loads)
    private static float _seenMap = -1f;
    private static bool _ran;
    // AutoTest.Update (runs during events too, unlike this class's tick): RunPress
    private static (Last.Map.PropertyEvent Prop, int Id, float At)? _lent;
    internal static void TestPress()
    {
        float t = Time.unscaledTime;
        if (_lent is { } l && t >= l.At) { try { l.Prop.ScriptId = l.Id; } catch { } _lent = null; }
        TestIdleTick(t);
        if (!_ran || _ranAt <= 0 || t - _ranAt >= (AutoTest.RunPress?.Value ?? 0f) || _early || t < _press) return;
        _press = t + 0.8f;
        GameInput.Hold(Il2CppSystem.Input.Key.Action, "confirm", 0.12f);
        if (_presses++ % 10 == 0) Plugin.L.LogInfo($"[MAPS] test: press {_presses} ({t - _ranAt:F0} s after the script)");
    }

    // the script ran and its RunPress time is over, or it finished early (AutoTest's Path walks after it)
    internal static bool TestScriptDone => _ran && (_early || Time.unscaledTime - _ranAt >= (AutoTest.RunPress?.Value ?? 0f) + 2f);

    // Early finish: the scene is over when, for IdleFor seconds on end, the game is in its Player state (the
    // player has control: no event, message, battle or map change; SubSceneManagerMainGame) and no reserved script
    // waits for the next arrival (a battle's follow-up). Not before MinRun seconds, so a late start is not missed.
    private const float IdleFor = 4f, MinRun = 6f;
    private static float _idleSince = -1f;
    private static bool _early;
    private static string _lastState = "";
    private static Last.Management.SubSceneManagerMainGame? _main;
    private static void TestIdleTick(float t)
    {
        if (!_ran || _ranAt <= 0 || _early) return;
        string state;
        try
        {
            var cur = Last.Management.SceneManager.Instance?.GetCurrentSubSceneManager();
            _main = cur?.TryCast<Last.Management.SubSceneManagerMainGame>();
            state = _main != null ? _main.GetCurrentState().ToString() : "none";
        }
        catch { _main = null; state = "none"; }
        if (state != _lastState) { Plugin.L.LogInfo($"[MAPS] test: game state {state} ({t - _ranAt:F1} s after the script)"); _lastState = state; }
        bool idle = state == "Player" && !OpeningGate.ReservedPending && !SceneShowing() && !FfiSceneSkip.Running;
        if (!idle) { _idleSince = -1f; return; }
        if (_idleSince < 0) _idleSince = t;
        if (t - _ranAt >= MinRun && t - _idleSince >= IdleFor)
        {
            _early = true;
            Plugin.L.LogInfo($"[MAPS] test: the script is over ({t - _ranAt:F0} s after it started; idle {IdleFor} s)");
        }
    }

    // A scene can hand back the Player state while it still plays (a test-started script: the class change at 1.4 s):
    // its party stand-ins still show, or the player is still hidden.
    private static Last.Map.FieldController? _idleFc;
    private static bool SceneShowing()
    {
        try
        {
            if (_idleFc == null || _idleFc.WasCollected) _idleFc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
            var list = _idleFc?.residentPartyEntityList;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null && list[i].gameObject.activeInHierarchy) return true;
            var pl = UnityEngine.Object.FindObjectOfType<Last.Entity.Field.FieldPlayer>();
            return pl == null || !pl.gameObject.activeInHierarchy;
        }
        catch { _idleFc = null; return false; }
    }

    private static void TestGil()
    {
        int g = AutoTest.Gil?.Value ?? 0;
        if (g <= 0) return;
        try { Last.Management.UserDataManager.Instance().OwendGil = g; Plugin.L.LogInfo($"[MAPS] test: gil {g}"); }
        catch (Exception e) { Plugin.L.LogWarning("[MAPS] test gil: " + e.Message); }
    }

    // GIVE=6059,6052: those contents into the bag (a scene that uses a key item)
    private static void TestGive()
    {
        string list = AutoTest.Give?.Value ?? "";
        if (list.Length == 0) return;
        var items = new Last.Management.OwnedItemClient();
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int id))
                try { items.AddOwnedItem(id, 1); Plugin.L.LogInfo($"[MAPS] test: gave content {id}"); }
                catch (Exception e) { Plugin.L.LogWarning($"[MAPS] test give {id}: {e.Message}"); }
        // GIVE=...,optimal: then the equip menu's Optimal (FFV's SetStrongestEquip) for each party member
        if (list.Contains("optimal"))
            try
            {
                var jobs = string.Join(" ", Last.Management.UserDataManager.Instance().GetOwnedCharactersClone(false).ToArray()
                    .Where(c => c != null).Select(c => $"[{c.Id}] job {c.JobId}"));
                Plugin.L.LogInfo($"[MAPS] test: before Optimal ({jobs}): {StartEquipment.Summary()}");
                var client = new Last.Management.OwnedCharacterClient();
                foreach (var c in Last.Management.UserDataManager.Instance().GetOwnedCharactersClone(false))
                    if (c != null) client.SetStrongestEquip(c.Id);
                Plugin.L.LogInfo($"[MAPS] test: after Optimal: {StartEquipment.Summary()}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[MAPS] test optimal: " + e.Message); }
    }

    private static bool _placed;
    // RunAt x:y: the party onto that cell (FieldController's cell <-> world conversion, as FFV's landing does)
    private static void TestPlace(string spec)
    {
        var p = spec.Split(':');
        if (p.Length < 2 || !int.TryParse(p[0], out int x) || !int.TryParse(p[1], out int y)) return;
        float? z = p.Length > 2 && float.TryParse(p[2], out float pz) ? pz : null;     // the level: 349 Bottom, 149 Upper
        var fc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
        var pl = UnityEngine.Object.FindObjectOfType<Last.Entity.Field.FieldPlayer>();
        if (fc == null || pl == null) { Plugin.L.LogWarning("[MAPS] test: RunAt: no field / player"); return; }
        var cell = fc.ConvertWorldPositionToCellPosition(pl.transform.position);
        var to = fc.ConvertCellPositionToWorldPosition(new Vector3(x, y, cell.z));
        // through the entity's own Init (cell, level and Unity layer together: a bare transform move leaves the
        // entity's cell behind, so the triggers it walks over and a script's Route act on the old one)
        float zz = z ?? pl.transform.position.z;
        var layer = zz > 300f ? LayerSetting.Layers.BottomLayer : zz > 200f ? LayerSetting.Layers.GroundLayer : LayerSetting.Layers.UpperLayer;
        Plugin.L.LogInfo($"[MAPS] test: RunAt {x}:{y}: player cell {cell} world {pl.transform.position} -> ({to.x}, {to.y}, {zz}) {layer}");
        pl.Init(new Vector3(to.x, to.y, zz), layer, 0);
    }

    private static float _ranAt, _press;
    private static int _presses;
    // AutoTest Leader: R1 (SwitchRight) n times once the player has control, 0.5 s apart: another member leads
    private static int _leaderPresses;
    private static float _leaderNext;
    private static void TestLeader()
    {
        int want = AutoTest.Leader?.Value ?? 0;
        float t = Time.unscaledTime;
        if (_leaderPresses >= want || t - _seenMap < 1f || t < _leaderNext) return;
        string st;
        try { st = Last.Management.SceneManager.Instance?.GetCurrentSubSceneManager()?.TryCast<Last.Management.SubSceneManagerMainGame>()?.GetCurrentState().ToString() ?? "none"; }
        catch { return; }
        if (st != "Player") return;                  // not while the map loads: the key would be lost
        _leaderNext = t + 0.5f;
        _leaderPresses++;
        GameInput.Hold(Il2CppSystem.Input.Key.SwitchRight, "leader", 0.12f);
        Plugin.L.LogInfo($"[MAPS] test: leader switch {_leaderPresses}/{want}");
    }

    private static void TestScript()
    {
        if (_seenMap >= 0) TestLeader();
        if (_ran) return;
        int map;
        try { map = UserDataManager.Instance().CurrentMapId; } catch { return; }
        if (map < 1001 || UnityEngine.Object.FindObjectOfType<FieldMap>() == null) return;
        if (_seenMap < 0 && AutoTest.StartMap > 0 && map != AutoTest.StartMap) return;      // the start map first
        if (_seenMap < 0) { _seenMap = Time.unscaledTime; FfiFlags.TestSet(AutoTest.Flags?.Value ?? ""); TestGil(); TestGive(); Recon.EncountProbe.Run(); FfiVehicles.TestPut(AutoTest.Vehicle?.Value ?? "", map); }
        string name = AutoTest.RunScript?.Value ?? "", at = AutoTest.RunAt?.Value ?? "";
        if (!_placed && Time.unscaledTime - _seenMap >= 2f) { _placed = true; TestPlace(at); }
        if (name.Length == 0) { if (at.Length == 0 || _placed) _ran = true; return; }
        if (Time.unscaledTime - _seenMap < (AutoTest.RunDelay?.Value ?? 4f)) return;
        _ran = true;
        // the entity whose script it is (script row 10000 + FFI's id), talked to through FFV's own event path
        int row = 0;
        foreach (var l in FfiMapRows.Script)
            if (l.Substring(l.IndexOf(',') + 1) == name) row = int.Parse(l.Substring(0, l.IndexOf(',')));
        foreach (int g in FfiSummoner.Groups) if (FfiSummoner.ScriptName(g) == name) row = FfiSummoner.Row(g);
        if (row == 0) { Plugin.L.LogWarning($"[MAPS] test: RunScript {name}: no such script row"); return; }
        Last.Entity.Field.FieldEntity? who = null;
        foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEntity>())
            if (e?.Property?.TryCast<Last.Map.PropertyEvent>()?.ScriptId == row) { who = e; break; }
        // an arrival script (a ChangeMap's, e.g. sc_e_0044_1) is on no entity: lend it to one of the map's event
        // entities for the talk, and give that one its own back a few seconds later (TestIdleTick)
        if (who == null && row > 0)
            foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEntity>())
                if (e?.Property?.TryCast<Last.Map.PropertyEvent>() is { } pe)
                {
                    _lent = (pe, pe.ScriptId, Time.unscaledTime + 3f);
                    pe.ScriptId = row;
                    who = e;
                    Plugin.L.LogInfo($"[MAPS] test: {name} is on no entity (an arrival script): lent to {e.name}");
                    break;
                }
        var proc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController?.eventHandle?.TryCast<Last.Map.EventProcedure>();
        // (an entity must carry it: EventProcedure.ExecuteScriptFromTimer by name falls back to sc_e_0001, the opening)
        if (who == null || proc == null) { Plugin.L.LogWarning($"[MAPS] test: RunScript {name} (row {row}): entity {(who == null ? "not found" : "ok")}, event procedure {(proc == null ? "missing" : "ok")}"); return; }
        var act = proc.RequestActionTask(who, Last.Map.EventActionDefine.RunScript, who.gameObject);
        _ranAt = Time.unscaledTime;
        Plugin.L.LogInfo($"[MAPS] test: RunScript {name} (row {row}) on map {map}: talk -> {(act == null ? "none" : act.GetType().Name)}");
    }

    // test only: once per map, the chests FFV built (content, count, flag as FFV read them from the entity)
    private static int _chestMap = -1;
    private static float _chestNext;
    private static void TestChests()
    {
        if (Time.unscaledTime < _chestNext) return;
        _chestNext = Time.unscaledTime + 2f;
        int map;
        try { map = UserDataManager.Instance().CurrentMapId; } catch { return; }
        if (map == _chestMap || map < 1002) return;
        var boxes = UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldTresureBox>();
        var fx = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
        if ((boxes == null || boxes.Length == 0) && (fx == null || fx.Length == 0)) return;
        _chestMap = map;
        var names = new Dictionary<string, int>();
        foreach (var p in fx)
        {
            var r = (p.transform.parent != null ? p.transform.parent.name + "/" : "") + p.name + (p.isPlaying ? "" : " (stopped)");
            var rend = p.GetComponent<ParticleSystemRenderer>();
            if (rend != null && rend.sharedMaterial != null) r += $" [{rend.sharedMaterial.name} / {(rend.sharedMaterial.shader != null ? rend.sharedMaterial.shader.name : "no shader")}]";
            else r += " [no material]";
            names[r] = names.TryGetValue(r, out int c) ? c + 1 : 1;
        }
        Plugin.L.LogInfo($"[MAPS] test effects on map {map}: {fx.Length} particle systems under " + string.Join(", ", names.Select(kv => $"{kv.Key} x{kv.Value}")));
        var sb = new System.Text.StringBuilder($"test chests on map {map}:");
        foreach (var b in boxes)
        {
            sb.Append($" [{b.transform.position.x:F0},{b.transform.position.y:F0}");
            foreach (var pi in b.GetType().GetProperties())
            {
                if (!pi.PropertyType.Name.Contains("Property")) continue;
                object prop = null;
                try { prop = pi.GetValue(b); } catch { }
                if (prop == null) continue;
                foreach (var q in prop.GetType().GetProperties())
                {
                    string n = q.Name.ToLowerInvariant();
                    if (q.Name.StartsWith("_")) continue;
                    if (!(n.Contains("content") || n.Contains("flag") || n.Contains("message"))) continue;
                    try { sb.Append($" {q.Name}={q.GetValue(prop)}"); } catch { }
                }
            }
            sb.Append(']');
        }
        Plugin.L.LogInfo("[MAPS] " + sb);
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
                // entity sets (ev_e_*, shown by the map's entry script by flags): trimmed as the default entities
                var sets = new JsonArray();
                foreach (var es in map["entity"]!.AsArray())
                {
                    string ename = (string)es!["name"]!, easset = (string)es["asset"]!;
                    string epath = Path.Combine(dir, easset + ".json");
                    if (!File.Exists(epath)) continue;
                    Put(easset, Text(easset, TrimEntities(File.ReadAllText(epath), (string)map["name"]!, out int edropped, sellers: false)));
                    if (edropped > 0) Plugin.L.LogInfo($"[MAPS] {package} {ename}: {edropped} objects dropped ({string.Join(", ", LastDropped)})");
                    sets.Add(new JsonObject { ["name"] = ename, ["asset"] = easset });
                }
                map["entity"] = sets;
                // scripts: those FfiScripts runs (FfiScripts.Allowed), with our ids
                var scripts = new JsonArray();
                foreach (var sc in map["script"]!.AsArray())
                {
                    string name = (string)sc!["name"]!, asset = (string)sc["asset"]!;
                    if (!FfiScripts.Allowed(name)) continue;
                    string remapped;
                    try { remapped = FfiScripts.Remap(File.ReadAllText(Path.Combine(dir, asset + ".json")), name); }
                    catch (Exception e) { Plugin.L.LogWarning($"[SCRIPTS] {package}: {name} left out ({e.Message})"); continue; }
                    Put(asset, Text(asset, remapped));
                    scripts.Add(new JsonObject { ["name"] = name, ["asset"] = asset });
                }
                map["script"] = scripts;
                foreach (var (k, v) in map.ToList())
                {
                    if (k == "name" || v is not JsonValue jv || !jv.TryGetValue<string>(out var asset)) continue;
                    string text = File.ReadAllText(Path.Combine(dir, asset + ".json"));
                    if (k == "entity_default") text = TrimEntities(text, (string)map["name"]!, out _);
                    if (k == "damage") text = DamageCells(text);
                    if (k == "tilemap") { text = FarGroups(text, pm, cacheDir); FfiRoofs.Note((string)map["name"]!, text); }
                    Put(asset, Text(asset, text));
                }
                // the summoner's scene (FfiSummoner), now that Sellers gave him his entity
                if (_summoners.TryGetValue((string)map["name"]!, out var su))
                {
                    string sname = FfiSummoner.ScriptName(su.Group);
                    Put(sname, Text(sname, FfiSummoner.Script(su.Group, su.Me, su.Priest)));
                    scripts.Add(new JsonObject { ["name"] = sname, ["asset"] = sname });
                    Plugin.L.LogInfo($"[SUMMONER] {map["name"]}: scene script {sname} (summoner entity {su.Me}, priest {su.Priest})");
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

    // FFI's far backgrounds (a tilemap image layer: tex_asset_group, textures / image paths) in groups of our own,
    // <group>_ff1, from ff1-cache/map/Map_Far/<group> (the extractor): the prologue's and ending's backdrops
    // (map_far_map_40001 / 40003, without which the map never finishes loading), the observatory's world view
    // (map_far_sc_e_0050, and its near layer's scope mask map_near_sc_e_0050 from Map_Near: without it the
    // observatory map never finished loading either) and the sky of FFI's high places (map_far_background, whose FFV group has other
    // images). Keys as FFV's far groups: the file name -> .../Map_Far/<group>/<name>, as Sprites. The groups FFV
    // shares textures through (map_far_world: WorldMap; map_near_common) stay as they are.
    private static readonly HashSet<string> FarKept = new() { "", "map_far_world", "map_near_common" };
    private static readonly HashSet<string> FarDone = new();
    private static string FarGroups(string json,
        Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm, string cacheDir)
    {
        var root = JsonNode.Parse(json)!;
        var groups = new HashSet<string>();
        void Find(JsonNode? x)
        {
            if (x is JsonObject o)
            {
                if (o["properties"] is JsonArray props)
                    foreach (var p in props)
                        if ((string?)p?["name"] is "tex_asset_group" or "mask_asset_group" && (string?)p!["value"] is string g && !FarKept.Contains(g)) groups.Add(g);
                foreach (var (_, v) in o) Find(v);
            }
            else if (x is JsonArray a) foreach (var v in a) Find(v);
        }
        Find(root);
        if (groups.Count == 0) return json;
        foreach (var g in groups)
        {
            if (!FarDone.Add(g)) continue;
            string kind = g.StartsWith("map_near") ? "Map_Near" : "Map_Far";   // a near layer's mask (the scope)
            string dir = Path.Combine(cacheDir, kind, g), own = g + "_ff1";
            if (kind == "Map_Near" && pm.ContainsKey("map_near_common"))
                foreach (var kv in pm["map_near_common"]) { Plugin.L.LogInfo($"[MAPS] FFV's map_near_common: {kv.Key} = {kv.Value}"); break; }
            if (!Directory.Exists(dir)) { Plugin.L.LogWarning($"[MAPS] far background {g}: missing {dir}"); continue; }
            var table = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            foreach (var png in Directory.GetFiles(dir, "*.png"))
            {
                string name = Path.GetFileNameWithoutExtension(png), address = $"{Root}{kind}/{own}/{name}";
                var tex = Texture(png, name);
                if (tex == null) continue;
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sp.name = name;
                sp.hideFlags = HideFlags.HideAndDontSave;
                Ours[address] = sp;
                table.Add(name, address);
            }
            if (!pm.ContainsKey(own)) pm.Add(own, table);
            Plugin.L.LogInfo($"[MAPS] far background {g} -> {own} ({table.Count} images)");
        }
        // every string naming the group (tex_asset_group, textures, an image layer's image) -> ours
        string text = root.ToJsonString();
        foreach (var g in groups) text = text.Replace($"\"{g}\"", $"\"{g}_ff1\"").Replace($"/{g}/", $"/{g}_ff1/");
        return text;
    }

    // FFI's damage floors (lava): FFI's tile_damage has one row, id 1 = 1 HP a step with sound 5 (ff0_field
    // "pain_ground", in both games' tables). FFV's own row 1 is far stronger (a test party went from full HP to 1 in
    // two lava steps, 2026-12-13), so FFI's row is added as 1000 + its id and FFI's damage.json cells point there
    // (DamageCells). FFV's rows are never touched.
    internal const int TileDamageBase = 1000;
    private static readonly string[] FfiTileDamage = { "1,1,0,5" };
    private static void AddTileDamage(MasterManager mm)
    {
        var td = mm.GetList<TileDamage>();
        if (td == null) return;
        var ffv = new List<string>();
        foreach (var kv in td) if (kv.Key < TileDamageBase) ffv.Add($"{kv.Key}: {kv.Value.DamageValue} hp, condition {kv.Value.ConditionId}, se {kv.Value.FieldSeAssetId}");
        int n = 0;
        foreach (var line in FfiTileDamage)
        {
            var p = line.Split(',');
            int id = TileDamageBase + int.Parse(p[0]);
            if (td.ContainsKey(id)) continue;
            p[0] = id.ToString();
            td[id] = new TileDamage(string.Join(",", p));
            n++;
        }
        Plugin.L.LogInfo($"[MAPS] tile_damage: {n} FFI row(s) as {TileDamageBase}+ (1 hp a step); FFV's: {string.Join("; ", ffv)}");
    }

    // a damage.json (Tiled tile layers, cell = tile_damage id): FFI's ids -> ours
    private static string DamageCells(string text)
    {
        var j = JsonNode.Parse(text)!;
        void Walk(JsonNode? n)
        {
            if (n is not JsonObject o) return;
            if (o["data"] is JsonArray data)
                for (int i = 0; i < data.Count; i++)
                    if (data[i] is JsonValue v && v.TryGetValue<int>(out int id) && id > 0) data[i] = TileDamageBase + id;
            if (o["layers"] is JsonArray layers) foreach (var l in layers) Walk(l);
        }
        Walk(j);
        return j.ToJsonString();
    }

    private static bool AddRows()
    {
        var mm = MasterManager.Instance;
        var maps = mm?.GetList<Map>();
        var areas = mm?.GetList<Area>();
        if (maps == null || areas == null || maps.Count == 0) return false;
        int n = 0;
        // FFI's random battles (dungeons) when FFI's monsters are on: FFI's steps and set (columns 8..11)
        var battles = new Dictionary<int, (int Min, int Max, int Subtract, int Set)>();
        if (FfiMonsters.On) foreach (var e in FfiMapRows.Encounters) battles[e.Map] = (e.Min, e.Max, e.Subtract, e.Set);
        foreach (var line in FfiMapRows.Map)
        {
            int id = int.Parse(line.Substring(0, line.IndexOf(',')));
            if (maps.ContainsKey(id)) continue;                                // never overwrite
            string row = line;
            if (battles.TryGetValue(id, out var b))
            {
                var p = line.Split(',');
                p[8] = b.Min.ToString(); p[9] = b.Max.ToString(); p[10] = b.Subtract.ToString(); p[11] = b.Set.ToString();
                row = string.Join(",", p);
            }
            maps[id] = new Map(row);
            n++;
        }
        foreach (var line in FfiMapRows.Area)
        {
            int id = int.Parse(line.Substring(0, line.IndexOf(',')));
            if (!areas.ContainsKey(id)) areas[id] = new Area(line);
        }
        FfiScripts.AddRows();
        var ms = mm.GetList<MapScript>();
        int nms = 0;
        foreach (var line in FfiMapRows.MapScript)
        {
            int id = int.Parse(line.Substring(0, line.IndexOf(',')));
            if (!ms.ContainsKey(id)) { ms[id] = new MapScript(line); nms++; }
        }
        Plugin.L.LogInfo($"[MAPS] {nms} map_script rows (1000 + FFI's)");
        AddTileDamage(mm);
        var dict = MessageManager.Instance?.GetMessageDictionary();
        if (dict != null) foreach (var (k, v) in FfiMapRows.Messages) if (!dict.ContainsKey(k)) dict[k] = v;
        var c = maps[1002];
        Plugin.L.LogInfo($"[MAPS] {n} map rows added; check map 1002 = {c.MapName} group {c.AssetName} bgm {c.BgmId} area {c.AreaId}; " +
            $"{battles.Count} with FFI's random battles{(battles.Count > 0 ? $" (map 1073: set {maps[1073].MonsterSetId}, steps {maps[1073].RequiredStepsMin})" : "")}");
        return true;
    }

    // FFI's world entity sets (WorldMap): its triggers, people / props and effects the way the towns' are made;
    // false = drop the object
    internal static bool WorldObject(JsonNode obj, int type)
    {
        if (type == Trigger) { ScriptOf(obj); return true; }
        if (type == Person || type == Shopkeeper) return PersonEntity(obj);
        if (type == Animated || type == Effect) return EffectEntity(obj);
        return true;
    }

    private static readonly List<string> LastDropped = new();
    private static string TrimEntities(string json, string mapName, out int dropped, bool sellers = true)
    {
        LastDropped.Clear();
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
                    string nm = $"{(string?)objs[i]?["name"]}(t{type} a{Prop(objs[i]!, "asset_id")?["value"]})";
                    int before = gone;
                    if (!Kept.Contains(type)) { objs.RemoveAt(i); gone++; }
                    else if (type == MapChange) Retarget(objs[i]!);
                    else if (type == Trigger) ScriptOf(objs[i]!);
                    else if ((type == Person || type == Shopkeeper) && !PersonEntity(objs[i]!)) { objs.RemoveAt(i); gone++; }
                    else if (type == Chest && !ChestEntity(objs[i]!, mapName)) { objs.RemoveAt(i); gone++; }
                    else if (type == Inspect && !InspectEntity(objs[i]!)) { objs.RemoveAt(i); gone++; }
                    else if ((type == Animated || type == Effect) && !EffectEntity(objs[i]!)) { objs.RemoveAt(i); gone++; }
                    if (gone > before) LastDropped.Add(nm);
                }
            }
        }
        if (root["layers"] is JsonArray top) { Walk(top); if (sellers) Sellers(top, mapName); }
        dropped = gone;
        return root.ToJsonString();
    }

    // the special sellers (5.3, docs/ITEMS.md): a magus (Time Magic) in the Black Magic shop, a dark knight
    // (Spellblade) in the weapon shop, a bard (songs) in the White Magic shop, a hooded figure (summons) in the
    // church. tools/maps/gen.py places them and writes each as a shopkeeper object (FfiMapRows.Sellers); here they
    // get object and entity ids after the map's highest, next to the map's people. Left out when their sprite
    // did not load.
    private const int SellerIds = 9000;
    private static readonly Dictionary<string, (int Group, int Me, int Priest)> _summoners = new();
    private static void Sellers(JsonArray layers, string mapName)
    {
        var mine = FfiMapRows.Sellers.Where(s => s.Map == mapName).ToList();
        if (mine.Count == 0) return;
        int maxId = 0, maxEntity = 0;
        JsonArray where = null, first = null;
        void Scan(JsonArray ls)
        {
            foreach (var l in ls)
            {
                if (l?["layers"] is JsonArray sub) Scan(sub);
                if (l?["objects"] is not JsonArray objs) continue;
                first ??= objs;
                foreach (var o in objs)
                {
                    maxId = Math.Max(maxId, (int)o!["id"]!);
                    if (Prop(o, "entity_id") is JsonNode e) maxEntity = Math.Max(maxEntity, (int)e["value"]!);
                    if ((int?)Prop(o, "object_type")?["value"] is Person or Shopkeeper) where ??= objs;
                }
            }
        }
        Scan(layers);
        // ids far above the map's, so the entity sets (ev_e_*, which add their own ids) never meet them
        maxId = Math.Max(maxId, SellerIds); maxEntity = Math.Max(maxEntity, SellerIds);
        foreach (var s in mine)
        {
            var o = JsonNode.Parse(s.Json)!;
            if (!FfiMapObjects.HasRow((int)Prop(o, "asset_id")!["value"]!)) { Plugin.L.LogWarning($"[MAPS] {mapName}: no sprite for the {s.Kind} seller"); continue; }
            o["id"] = ++maxId;
            Prop(o, "entity_id")!["value"] = ++maxEntity;
            if (s.Kind == "summon")
            {
                int group = FfiSummoner.Person(o, out int priest);
                _summoners[mapName] = (group, maxEntity, priest);
            }
            (where ?? first)?.Add(o);
        }
    }

    private static JsonNode Prop(JsonNode obj, string name)
    {
        if (obj["properties"] is JsonArray props)
            foreach (var p in props)
                if ((string?)p?["name"] == name) return p;
        return null;
    }

    // a person: FFI's sprite as our mapobject row, FFI's message as ours, no script yet. False = leave it out
    // (its sprite is not bundled).
    private static bool PersonEntity(JsonNode obj)
    {
        var asset = Prop(obj, "asset_id");
        if (asset == null || !FfiMapObjects.Has((int)asset["value"]!)) return false;
        asset["value"] = 1000 + (int)asset["value"]!;
        foreach (var key in new[] { "message_key", "close_message_key" })
        {
            var msg = Prop(obj, key);
            if (msg != null && (string?)msg["value"] is { Length: > 0 } k && k != "None") msg["value"] = TextKey(k);
        }
        var group = Prop(obj, "product_group_id");
        if (group != null && (int)group["value"]! > 0) group["value"] = 1000 + (int)group["value"]!;
        var script = Prop(obj, "script_id");
        if (script != null) script["value"] = FfiScripts.Row((int)script["value"]!);
        return true;
    }

    private static bool EffectEntity(JsonNode obj)
    {
        ScriptOf(obj);
        var asset = Prop(obj, "asset_id");
        int row = asset == null ? 0 : FfiMapObjects.Row((int)asset["value"]!);
        if (row == 0) return false;
        asset!["value"] = row;
        return true;
    }

    // an inspected spot: kept when it has no sprite, no script and a message (FFI's text as ours)
    // an inspect object: its text and / or script; a visible one (asset: the Earth Cave's tablets, which the Earth
    // Rod removes) with FFI's sprite as our mapobject row; an invisible blocker (collision, nothing to say: the
    // Citadel of Trials' GeneralEventObject) as it is
    private static bool InspectEntity(JsonNode obj)
    {
        var asset = Prop(obj, "asset_id");
        bool visible = (int?)asset?["value"] is int a && a != 0;
        if (visible)
        {
            int row = FfiMapObjects.Row((int)asset!["value"]!);
            if (row == 0) return false;
            asset["value"] = row;
        }
        var msg = Prop(obj, "message_key");
        bool text = msg != null && (string?)msg["value"] is { Length: > 0 } k && k != "None";
        if (text) msg!["value"] = TextKey((string)msg["value"]!);
        bool script = (int?)Prop(obj, "script_id")?["value"] is int sc && sc != 0;
        if (script) ScriptOf(obj);
        bool blocks = Prop(obj, "collision")?["value"] is JsonValue c && c.TryGetValue<bool>(out bool cb) && cb;
        return text || script || visible || blocks;
    }

    // a chest: our contents and flag; false = leave it out (no row for its contents)
    private static bool ChestEntity(JsonNode obj, string mapName)
    {
        if (_chests == null)
        {
            _chests = new();
            foreach (var c in FfiItemRows.Chests) _chests[(c.Map, c.Entity)] = (c.Content, c.Count, c.Gil);
        }
        var eid = Prop(obj, "entity_id");
        if (eid == null || !_chests.TryGetValue((mapName, (int)eid["value"]!), out var c2)) return false;
        Set(obj, "content_id", c2.Content);
        Set(obj, "content_num", c2.Count);
        var flag = Prop(obj, "flag_id");
        if (flag != null) flag["value"] = TreasureFlagBase + (int)flag["value"]!;
        var msg = Prop(obj, "message_key");
        string k = (string?)msg?["value"] ?? "";
        // FFI's two chest lines ("The chest contained (ITEM_N)!" / "(NUM) gil!"), by what the chest holds now
        if (k == "MSG_OTHER_11" || k == "MSG_OTHER_12" || k == "") k = c2.Gil ? "MSG_OTHER_12" : "MSG_OTHER_11";
        if (msg != null) msg["value"] = TextKey(k);
        ScriptOf(obj);                                  // a guarded / event chest keeps its script (stage 3)
        return true;
    }

    // an object's FFI script -> our script row (FfiScripts.Row: 10000 + FFI's id), 0 when it has none we run
    private static void ScriptOf(JsonNode obj)
    {
        var script = Prop(obj, "script_id");
        if (script != null && (int)script["value"]! != 0) script["value"] = FfiScripts.Row((int)script["value"]!);
    }

    private static void Set(JsonNode obj, string name, int value)
    {
        var p = Prop(obj, name);
        if (p != null) p["value"] = value;
    }

    // FFI's story text key -> ours: MSG_KON_CTY_30 -> MSG_FF1_KON_CTY_30
    internal static string TextKey(string ffi) => "MSG_FF1_" + (ffi.StartsWith("MSG_") ? ffi.Substring(4) : ffi);

    // FFI's story and system text (ff1-cache/data/Message/story_mes_en.txt, system_en.txt; English as the rest of
    // the mod) under our keys (keys already there, e.g. FfiItems' names, are left alone);
    // put back whenever FFV rebuilds its message dictionary (language change)
    private static List<(string, string)> _story;
    private static int _msgCount = -1;
    private static void Messages()
    {
        var dict = MessageManager.Instance?.GetMessageDictionary();
        if (dict == null || dict.Count == 0) return;
        if (_story == null)
        {
            _story = new();
            foreach (var name in new[] { "story_mes_en.txt", "system_en.txt" })
            {
                string file = Path.Combine(CacheSprites.CacheRoot, "data", "Message", name);
                if (File.Exists(file))
                    foreach (var line in File.ReadAllLines(file))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0) _story.Add((TextKey(line.Substring(0, tab)), line.Substring(tab + 1).Replace("\\n", "\n")));
                    }
                else Plugin.L.LogWarning($"[MAPS] missing {file} (run the extractor): people say nothing");
            }
        }
        if (dict.Count == _msgCount || _story.Count == 0) return;
        int added = 0;
        foreach (var (k, v) in _story) if (!dict.ContainsKey(k)) { dict[k] = v; added++; }
        FfiSummoner.Messages(dict);
        bool first = _msgCount < 0;
        _msgCount = dict.Count;
        if (first) Plugin.L.LogInfo($"[MAPS] FFI story text: {added} lines as MSG_FF1_*; check MSG_FF1_KON_CTY_30 = '{MessageManager.Instance.GetMessage("MSG_FF1_KON_CTY_30")}'");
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
