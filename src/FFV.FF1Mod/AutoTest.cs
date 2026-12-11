using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Defaine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// Self-test runner, switch [AutoTest] Run = Off | NewGame (default Off). Drives the game without a person
// and logs one result line, so a test can run start to finish from tools/autotest.sh:
//   1. title: at "press any button" (state None) switches the title state machine to Select until the title menu is up (state Select),
//      then runs the menu's own New Game command (commandController.OnKeyAction(NewGame));
//   2. party screen ([NewGame] Flow = Menu): presses Done, Confirm, Suggest, Done, Left (Yes), Confirm through
//      MenuInput (the screen's normal input path): starts with the default classes, names suggested if empty;
//   3. map: after the party is confirmed, watches FFV's map loading (MapLoadProcessor task machine) and the
//      player; logs
//        [AUTOTEST] RESULT loaded map=<id> pos=(x,y) after <s> s
//        [AUTOTEST] RESULT stuck after <s> s: tasks [...]          (no finish within TimeoutSeconds)
//        [AUTOTEST] RESULT failed: <why>                             (title / menu never reached)
//   4. waits HoldSeconds (time for a screenshot), then quits the game if QuitAfter.
// Never saves.
internal sealed class AutoTest : MonoBehaviour
{
    internal static ConfigEntry<string> Run;
    internal static ConfigEntry<float> Timeout, Hold;
    internal static ConfigEntry<bool> QuitAfter;
    internal static ConfigEntry<int> StartMapEntry;
    internal static ConfigEntry<bool> OpenMap;
    // test only: start map for StartMap (0 = normal); applies only while Run is on
    internal static int StartMap => On && StartMapEntry != null ? StartMapEntry.Value : 0;
    internal static bool On => Run != null && Run.Value == "NewGame";

    private enum Step { Title, PartyMenu, Loading, MapView, Hold, Done }
    private Step _step = Step.Title;
    private float _next, _stepAt, _start;
    private string _lastTitle = "";
    private readonly Queue<MenuKey> _keys = new();
    private Last.Entity.Field.FieldPlayer _player;
    private float _readySince = -1f;

    internal static void Start(ConfigFile cfg)
    {
        Run = cfg.Bind("AutoTest", "Run", "Off",
            new ConfigDescription("NewGame = drive title -> New Game -> party screen -> map by itself and log '[AUTOTEST] RESULT ...'. Test only; never saves.",
                new AcceptableValueList<string>("Off", "NewGame")));
        Timeout = cfg.Bind("AutoTest", "TimeoutSeconds", 45f, "Seconds after the party is confirmed before the map load counts as stuck.");
        Hold = cfg.Bind("AutoTest", "HoldSeconds", 3f, "Seconds to stay on the result before quitting.");
        QuitAfter = cfg.Bind("AutoTest", "QuitAfter", true, "Quit the game after the result.");
        StartMapEntry = cfg.Bind("AutoTest", "StartMap", 0, "Test only: start the new game on this map id (0 = normal; StartMap = WorldMap needed).");
        OpenMap = cfg.Bind("AutoTest", "OpenMap", false, "Test only: after the map loads, open the full-screen world map (the minimap button) and give the result there.");
        if (!On) return;
        if (OpenMap.Value) PatchGps();
        try { IL2CPPChainloader.AddUnityComponent<AutoTest>(); }
        catch (Exception e) { Plugin.L.LogError("[AUTOTEST] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo($"[AUTOTEST {Time.realtimeSinceStartup:F1}] " + s);

    public void Update()
    {
        try
        {
            if (_start == 0f) { _start = Time.unscaledTime; _stepAt = _start; L("start"); }
            GameInput.Tick();
            switch (_step)
            {
                case Step.Title: TitleStep(); break;
                case Step.PartyMenu: MenuStep(); break;
                case Step.Loading: LoadStep(); break;
                case Step.MapView: MapViewStep(); break;
                case Step.Hold:
                    if (Time.unscaledTime - _stepAt >= Hold.Value) Finish();
                    break;
            }
        }
        catch (Exception e)
        {
            Result("failed: exception " + e.Message);
            Plugin.L.LogError("[AUTOTEST] " + e);
        }
    }

    // Full-screen world map: press the minimap button (FFV's own callback), wait for it to open, result.
    private bool _mapOpened;
    private void MapViewStep()
    {
        float t = Time.unscaledTime - _stepAt;
        if (!_mapOpened && t > 1f)
        {
            _mapOpened = true;
            var ui = Last.Map.MapUIManager.Instance;
            if (ui == null) { Result("openmap: no MapUIManager"); return; }
            ui.CallClickMinimapButtonCallback();
            L("openmap: minimap button pressed");
        }
        if (t > 4f) Result($"openmap: {Gps()}; {_menuPoints}");
    }

    private static void PatchGps()
    {
        var h = new HarmonyLib.Harmony("ffv.ff1mod.autotest.gps");
        foreach (var m in typeof(Last.Management.GpsMenuUIManager).GetMethods())
            if (m.Name == "Show" && m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == typeof(Last.UI.GpsData))
                h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(AutoTest).GetMethod(nameof(ShowPrefix), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)));
    }
    // the points the full-screen map was opened with (logged in full, summarised in the result)
    private static string _menuPoints = "menu not opened";
    private static void ShowPrefix(Last.UI.GpsData gpsData)
    {
        var pts = gpsData?.GpsPoints;
        Plugin.L.LogInfo("[AUTOTEST] gps menu show: " + Points(pts));
        int shown = 0;
        if (pts != null) foreach (var p in pts) if (p != null && p.IsEnable && p.IsTraverse) shown++;
        _menuPoints = $"map points {pts?.Length ?? 0}, shown {shown}";
    }

    private static string Points(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Last.UI.GpsPoint> pts)
    {
        if (pts == null) return "null";
        var sb = new System.Text.StringBuilder($"{pts.Length}:");
        foreach (var p in pts) if (p != null) sb.Append($" {p.Id}/a{p.AreaId}/{p.AreaMesId}/en{(p.IsEnable ? 1 : 0)}/tr{(p.IsTraverse ? 1 : 0)}/off{(p.IsIconOff ? 1 : 0)}");
        return sb.ToString();
    }

    private void Go(Step s) { _step = s; _stepAt = Time.unscaledTime; L($"step {s}"); }

    private void Result(string what)
    {
        if (_step == Step.Hold || _step == Step.Done) return;
        Plugin.L.LogInfo($"[AUTOTEST] RESULT {what}");
        Go(Step.Hold);
    }

    private void Finish()
    {
        Go(Step.Done);
        if (!QuitAfter.Value) return;
        L("quit");
        Application.Quit();
    }

    // ---- 1. title ----
    private Last.UI.KeyInput.TitleWindowController _title;
    private float _noneSince = -1f;

    private void TitleStep()
    {
        if (Time.unscaledTime - _stepAt > 90f) { Result("failed: title menu not reached in 90 s"); return; }
        if (NewGameFlow.Active) { Go(Step.PartyMenu); return; }
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        if (!SceneManager.GetSceneByName("TitleScreen").isLoaded) return;
        if (_title == null)
        {
            foreach (var c in Resources.FindObjectsOfTypeAll<Last.UI.KeyInput.TitleWindowController>())
                if (c != null && c.gameObject.scene.IsValid()) { _title = c; break; }
            if (_title == null) return;
            L("title controller found");
        }
        string st;
        try { st = _title.stateMachine?.Current.ToString() ?? "?"; } catch { st = "?"; }
        if (st != _lastTitle) { _lastTitle = st; L($"title state {st}"); }
        if (st == "Select")
        {
            var act = _title.commandController?.OnKeyAction;
            if (act == null) return;
            L("New Game");
            act.Invoke(TitleCommandId.NewGame);
            _next = Time.unscaledTime + 3f;   // give the New Game window time to open
        }
        else if (st == "None")
        {
            // "press any button": FFV's input auto mode does not count as a press here (tested), so after a
            // short settle switch the title to its menu state directly, as a press would.
            if (_noneSince < 0f) _noneSince = Time.unscaledTime;
            if (Time.unscaledTime - _noneSince < 4f) return;
            L("press any button: title -> Select");
            _title.SetEnableStartObject(false);
            _title.stateMachine.Change(Last.UI.KeyInput.TitleWindowController.State.Select);
            _next = Time.unscaledTime + 2f;
        }
    }

    // ---- 2. party screen ----
    private void MenuStep()
    {
        if (!NewGameFlow.Active) { L("party confirmed"); Go(Step.Loading); return; }
        if (Time.unscaledTime - _stepAt > 30f) { Result("failed: party screen did not close in 30 s"); return; }
        if (_keys.Count == 0 && Time.unscaledTime - _stepAt < 1f)
            foreach (var k in new[] { MenuKey.Done, MenuKey.Confirm, MenuKey.Suggest, MenuKey.Done, MenuKey.Left, MenuKey.Confirm }) _keys.Enqueue(k);
        if (Time.unscaledTime < _next || _keys.Count == 0) return;
        _next = Time.unscaledTime + 0.4f;
        var key = _keys.Dequeue();
        L($"menu key {key}");
        MenuInput.Inject(key);
    }

    // ---- 3. map ----
    private void LoadStep()
    {
        float t = Time.unscaledTime - _stepAt;
        var tm = Last.Map.MapLoadProcessor.Instance?.taskMachine;
        int running = tm?.runningTaskList?.Count ?? -1;
        var fieldMap = UnityEngine.Object.FindObjectOfType<global::FieldMap>();
        bool map = fieldMap != null;
        if (_player == null && map)
            foreach (var p in Resources.FindObjectsOfTypeAll<Last.Entity.Field.FieldPlayer>())
                if (p != null && p.gameObject.scene.IsValid()) { _player = p; break; }
        // done = field map + player exist, no map-load task is left (the task machine may be gone: -1) and
        // FFV's own init check (the task its loader waits on) says complete
        bool init = false;
        try { init = Last.Map.MapLoadProcessor.Instance?.mapManager?.FieldMapInitCompleteWaitTask() ?? false; } catch { }
        if (!init) try { init = fieldMap?.mapManager?.FieldMapInitCompleteWaitTask() ?? false; } catch { }
        bool loading = LoadingVisible();
        bool ready = map && _player != null && running <= 0 && init && !loading;
        if (ready)
        {
            if (_readySince < 0f) _readySince = Time.unscaledTime;
            if (Time.unscaledTime - _readySince >= 1f)
            {
                var pos = _player.GetEntityPosition();
                string loaded = $"loaded map={CurMap()} pos=({pos.x:F0},{pos.y:F0}) after {t:F1} s; {Gps()}; {StartEquipment.Summary()}";
                if (OpenMap.Value) { L(loaded); Go(Step.MapView); }
                else Result(loaded);
            }
            return;
        }
        _readySince = -1f;
        if (t < Timeout.Value) return;
        var names = new List<string>();
        if (tm?.runningTaskList != null) foreach (var x in tm.runningTaskList) names.Add(WorldMapProbe.Describe(x));
        string where = _player != null ? $"({_player.GetEntityPosition().x:F0},{_player.GetEntityPosition().y:F0})" : "-";
        Result($"stuck after {t:F0} s: map={CurMap()} fieldMap={map} player={_player != null} pos={where} " +
               $"init={init} loadingScreen={loading} taskMachine={(tm == null ? "none" : running.ToString())} tasks [{string.Join(", ", names)}]");
    }

    // The "Now Loading" screen: any visible UI Text containing "Loading" (object names logged once).
    private float _nextLoadScan;
    private bool _loadingCached;
    private readonly HashSet<string> _loadingNames = new();
    private bool LoadingVisible()
    {
        if (Time.unscaledTime < _nextLoadScan) return _loadingCached;
        _nextLoadScan = Time.unscaledTime + 0.5f;
        bool any = false;
        foreach (var tx in UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Text>())
        {
            if (tx == null || !tx.isActiveAndEnabled || tx.text == null) continue;
            if (tx.text.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (tx.color.a <= 0.01f) continue;
            any = true;
            var t = tx.transform;
            if (_loadingNames.Add(tx.gameObject.name)) L($"loading screen text '{tx.text}' on {tx.gameObject.name} (parent {(t.parent != null ? t.parent.name : "-")})");
        }
        _loadingCached = any;
        return any;
    }

    // FFV's cached minimap data for the current map (which gps row it picked).
    private static string Gps()
    {
        try
        {
            var g = Last.Map.MapUIManager.Instance?.GetGpsCommonData();
            return g == null ? "gps none" : $"gps map={g.MapId} id={g.GpsId} area={g.CurrentAreaId} size={g.MapSize.Width}x{g.MapSize.Height}";
        }
        catch (Exception e) { return "gps ?" + e.Message; }
    }

    private static string CurMap()
    {
        try { return Last.Management.UserDataManager.Instance().CurrentMapId.ToString(); }
        catch { return "n/a"; }
    }
}
