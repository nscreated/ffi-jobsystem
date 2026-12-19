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
//   4. optional battle ([AutoTest] Battle = <monster_party id>): starts that encounter on the map through FFV's own
//      encounter call (FieldController IMapEncounter.ExcuteEncount) and logs
//        [AUTOTEST] RESULT battle party=<id> after <s> s: <name> #<monster id> hp a/b asset <id>; ...
//      once every enemy has a sprite, or 'battle failed: ...' after TimeoutSeconds;
//   5. waits HoldSeconds (time for a screenshot), then quits the game if QuitAfter.
// Never saves.
internal sealed class AutoTest : MonoBehaviour
{
    internal static ConfigEntry<string> Run;
    internal static ConfigEntry<float> Timeout, Hold;
    internal static ConfigEntry<bool> QuitAfter;
    internal static ConfigEntry<int> StartMapEntry, StartPointEntry, Battle, MenuShot;
    internal static ConfigEntry<string> MenuKeys;
    internal static ConfigEntry<float> BattleWatch;
    internal static ConfigEntry<int> EnemyHpPercent;
    internal static ConfigEntry<bool> PartyRefill, Walk, OpenMap, OpenMenu;
    internal static ConfigEntry<string> PathEntry;
    internal static ConfigEntry<float> SkipOpeningAt;
    internal static ConfigEntry<string> MainMenuKeys, Milestones, JobLevels, Magic, Items, Cast, BattleKeys;
    internal static ConfigEntry<int> FirstJob;
    internal static ConfigEntry<string> RunScript, Flags, Vehicle, RunAt;
    internal static ConfigEntry<int> Gil;
    internal static ConfigEntry<string> Give;
    internal static ConfigEntry<bool> SaveCheckEntry;
    internal static ConfigEntry<string> SaveKeep, SaveLoad;
    internal static ConfigEntry<bool> TitleConfig;
    internal static ConfigEntry<float> RunPress, RunDelay;
    internal static ConfigEntry<int> Leader;
    internal static ConfigEntry<bool> SceneSkip;
    internal static ConfigEntry<string> BgmTour;
    internal static ConfigEntry<bool> BgmKeep;
    internal static ConfigEntry<bool> Trace;
    internal static ConfigEntry<int> OpeningFrom;
    internal static ConfigEntry<float> ShotEvery;
    internal static ConfigEntry<string> ShotDir;
    private float _nextShot; private int _shotN;
    private bool _skipSent;
    // test only: start map for StartMap (0 = normal); applies only while Run is on
    internal static int StartMap => On && StartMapEntry != null ? StartMapEntry.Value : 0;
    // test only: start point (map entity object_id) on StartMap (0 = the default)
    internal static int StartPoint => On && StartPointEntry != null ? StartPointEntry.Value : 0;
    internal static bool On => Run != null && Run.Value == "NewGame";

    private enum Step { Title, PartyMenu, Loading, Battle, Walk, Path, Watch, MapView, MenuView, Hold, Done }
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
        StartPointEntry = cfg.Bind("AutoTest", "StartPoint", 0, "Test only: with StartMap, start on this point (entry object_id; 0 = default).");
        StartMapEntry = cfg.Bind("AutoTest", "StartMap", 0, "Test only: start the new game on this map id (0 = normal; StartMap = WorldMap needed).");
        Battle = cfg.Bind("AutoTest", "Battle", 0, "Test only: after the map loads, start a battle with this monster_party id (0 = none).");
        BattleWatch = cfg.Bind("AutoTest", "BattleWatchSeconds", 25f, "Test only: seconds to watch the battle (pressing Confirm for the party) before the result.");
        EnemyHpPercent = cfg.Bind("AutoTest", "EnemyHpPercent", 0, "Test only: when the battle starts, set each enemy's HP to this % of max (0 = leave), e.g. to reach a boss's low-HP phase.");
        PartyRefill = cfg.Bind("AutoTest", "PartyRefill", false, "Test only: keep the party's HP full while watching the battle, so the AI can be watched longer.");
        MenuShot = cfg.Bind("AutoTest", "MenuShot", -1, "Test only: stop on the party screen after this many of the scripted keys (0 main screen, 1 name error popup, 3 names filled, 4 start popup) and give the result there; -1 = off.");
        MainMenuKeys = cfg.Bind("AutoTest", "MainMenuKeys", "", "Test only: with OpenMenu, comma-separated keys (Up/Down/Left/Right/Confirm/Cancel) pressed in the main menu; the result is given there, menu open.");
        Milestones = cfg.Bind("AutoTest", "Milestones", "", "Test only: FFI progression milestones set after the map loads (Earth,Bahamut,Fire,Water,Wind; JobSystem). Never saved by tests.");
        BattleKeys = cfg.Bind("AutoTest", "BattleKeys", "", "Test only: with Battle, comma-separated keys (Confirm/Cancel/Up/Down/Left/Right/Wait) pressed in the battle, 0.7 s apart, instead of Confirm now and then; afterwards nothing is pressed (for a screenshot of the screen they lead to).");
        Cast = cfg.Bind("AutoTest", "Cast", "", "Test only: with Battle, comma-separated ability ids the party casts instead of Fight, one per act (SpellTest). Tokens: L<n> casters' level, HURT, STRONG (allies level 50, 9999 HP), ST<n> (allies start with condition n).");
        RunScript = cfg.Bind("AutoTest", "RunScript", "", "Test only: run this script of the start map 4 s after it loads (FfiMaps).");
        RunAt = cfg.Bind("AutoTest", "RunAt", "", "Test only: x:y[:z] (the map's cells, Tiled's tiles; z the level: 349 Bottom, 149 Upper) puts the party there 2 s after the start map loads, before RunScript starts (a script's walk then starts where the player would talk).");
        Trace = cfg.Bind("AutoTest", "Trace", true, "Test only: with RunScript or Vehicle, log every script instruction (ScriptTrace). Its Harmony trampolines catch an exception the game would throw (an Il2CppInterop log line instead), so a script that dies in the game goes on while traced: check a scene untraced too.");
        RunDelay = cfg.Bind("AutoTest", "RunDelay", 4f, "Test only: RunScript starts this many seconds after the start map loads (time for PathKeys to walk up to the script's entity).");
        Leader = cfg.Bind("AutoTest", "Leader", 0, "Test only: press SwitchRight (R1) this many times 1 s after the start map loads, so another member leads.");
        SceneSkip = cfg.Bind("AutoTest", "SceneSkip", false, "Test only: press Skip 1.5 s into every FFI story scene (FfiSceneSkip).");
        BgmTour = cfg.Bind("AutoTest", "BgmTour", "", "Test only: bgm ids to play in turn on the start map, 4 s each, through FFV's loader (FfiMusic; issue #8). Hold waits for it.");
        BgmKeep = cfg.Bind("AutoTest", "BgmKeep", true, "Test only: false = tracks FFV drops stay dropped (shows issue #8).");
        RunPress = cfg.Bind("AutoTest", "RunPress", 0f, "Test only: with RunScript, press Action every 0.8 s for this many seconds after the script starts (messages, battles).");
        Vehicle = cfg.Bind("AutoTest", "Vehicle", "", "Test only: id:x:y (tiles) puts that vehicle on the world map once the start map loads, e.g. 1004:203:146 (FfiVehicles).");
        Flags = cfg.Bind("AutoTest", "Flags", "", "Test only: FFI flags to set after the map loads, e.g. S1:7,S4:143,T2:244 (FfiFlags).");
        Gil = cfg.Bind("AutoTest", "Gil", 0, "Test only: when above 0, the party's gil after the map loads (shops).");
        SaveCheckEntry = cfg.Bind("AutoTest", "SaveCheck", false, "Test only: a save round trip with disk and cloud writes blocked (SaveCheck.cs). Off = tests never save.");
        SaveKeep = cfg.Bind("AutoTest", "SaveKeep", "", "Test only: with SaveCheck, also write the kept save (JSON) and its state to this file (never the game's save folder).");
        SaveLoad = cfg.Bind("AutoTest", "SaveLoad", "", "Test only: with SaveCheck, a file SaveKeep wrote: load it at the title instead of New Game, then compare.");
        TitleConfig = cfg.Bind("AutoTest", "TitleConfig", false, "Test only: at the title, open Options' config window instead of New Game (GameSwitchMenu).");
        Give = cfg.Bind("AutoTest", "Give", "", "Test only: content ids to put in the bag after the map loads, e.g. 6059,6052 (key items too).");
        FirstJob = cfg.Bind("AutoTest", "FirstJob", 0, "Test only: after the map loads, switch the first party member to this job id (0 = leave; JobSystem).");
        Items = cfg.Bind("AutoTest", "Items", "", "Test only: after the map loads, all = one of every FFI weapon, armor piece and new item in the bag (FfiItems).");
        Magic = cfg.Bind("AutoTest", "Magic", "", "Test only: after the map loads, give the party spells: all = every FFV spell and the new FFI ones, new = only the new ones (FfiMagic).");
        JobLevels = cfg.Bind("AutoTest", "JobLevels", "", "Test only: job:abilities pairs (e.g. 7:3,6:2) given to every FFI character after the map loads (JobSystem).");
        MenuKeys = cfg.Bind("AutoTest", "MenuKeys", "", "Test only: comma-separated party-screen keys (MenuKey names, e.g. Down,Confirm) to press instead of the scripted ones; the result is given on the screen they lead to (a last key Go carries on into the game).");
        OpenMap = cfg.Bind("AutoTest", "OpenMap", false, "Test only: after the map loads, open the full-screen world map (the minimap button) and give the result there.");
        OpeningFrom = cfg.Bind("AutoTest", "OpeningFrom", 0, "Test only: jump FFI's opening script to this instruction right after it starts (0 = from the beginning).");
        ShotEvery = cfg.Bind("AutoTest", "ShotEvery", 0f, "Test only: the game saves a screenshot every this many seconds (0 = off) to ShotDir as sNNN.png (the log is written late, so a script outside the game cannot time them).");
        ShotDir = cfg.Bind("AutoTest", "ShotDir", "", "Test only: folder for ShotEvery's screenshots.");
        SkipOpeningAt = cfg.Bind("AutoTest", "SkipOpeningAt", 0f, "Test only: press Skip this many seconds into FFI's opening (0 = watch it all).");
        OpenMenu = cfg.Bind("AutoTest", "OpenMenu", false, "Test only: after the map loads, open the main menu (menu key), close it again, and give the result after.");
        PathEntry = cfg.Bind("AutoTest", "Path", "", "Test only: after the map loads, hold these directions (Up:2,Left:0.5 = seconds each), then report the map the party is on (map changes).");
        Walk = cfg.Bind("AutoTest", "Walk", false, "Test only: after the map loads, walk left/right until a random battle starts, then watch it like Battle.");
        if (!On) return;
        bool scripted = RunScript.Value.Length > 0;              // a script's own battle (FfiMaps.TestScript)
        if (Battle.Value > 0 || Walk.Value || scripted) BattleLog.Patch();
        if ((scripted || Vehicle.Value.Length > 0) && Trace.Value) ScriptTrace.Patch();
        if ((Battle.Value > 0 || scripted || PathEntry.Value.Length > 0) && Cast.Value.Length > 0) SpellTest.Patch(Cast.Value);   // a walk can meet a scene's battle
        if (OpenMap.Value) PatchGps();
        if (SaveCheck.On) SaveCheck.Patch(new HarmonyLib.Harmony("ffv.ff1mod.autotest.savecheck"));
        else PatchNoSave();
        try { IL2CPPChainloader.AddUnityComponent<AutoTest>(); }
        catch (Exception e) { Plugin.L.LogError("[AUTOTEST] could not start: " + e); }
    }

    // the party's field HP (owned characters), for walk tests (damage floors)
    private static string FieldHp()
    {
        try
        {
            var hp = new List<string>();
            foreach (var c in Last.Management.UserDataManager.Instance().GetOwnedCharactersClone(false))
                if (c?.Parameter != null) hp.Add($"{c.Parameter.CurrentHP}/{c.Parameter.ConfirmedMaxHp()}");
            return string.Join(" ", hp);
        }
        catch (Exception e) { return "? " + e.Message; }
    }

    private static void L(string s) => Plugin.L.LogInfo($"[AUTOTEST {Time.realtimeSinceStartup:F1}] " + s);

    public void Update()
    {
        if (RunScript.Value.Length > 0) EnemyHp();
        if (On && ShotEvery.Value > 0 && ShotDir.Value.Length > 0 && Time.unscaledTime >= _nextShot)
        {
            _nextShot = Time.unscaledTime + ShotEvery.Value;
            string dir = ShotDir.Value.StartsWith("/") ? "Z:" + ShotDir.Value.Replace('/', '\\') : ShotDir.Value;   // Proton: Unix paths on Z:
            try { System.IO.Directory.CreateDirectory(dir); ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"s{++_shotN:000}.png")); if (_shotN == 1) L($"shots every {ShotEvery.Value} s to {dir}"); }
            catch (Exception e) { Plugin.L.LogWarning("[AUTOTEST] shot: " + e.Message); }
        }
        try
        {
            if (_start == 0f) { _start = Time.unscaledTime; _stepAt = _start; L("start"); }
            GameInput.Tick();
            FfiMaps.TestPress();
            SaveCheck.Tick();
            if (_step == Step.Hold) FfiMusic.TourTick();
            switch (_step)
            {
                case Step.Title: TitleStep(); break;
                case Step.PartyMenu: MenuStep(); break;
                case Step.Loading: LoadStep(); break;
                case Step.Battle: BattleStep(); break;
                case Step.Walk: WalkStep(); break;
                case Step.Path: PathStep(); break;
                case Step.Watch: WatchStep(); break;
                case Step.MapView: MapViewStep(); break;
                case Step.MenuView: MenuViewStep(); break;
                case Step.Hold:
                    if ((BgmTour?.Value ?? "").Length > 0 && !FfiMusic.TourDone) break;
                    // a script test (RunScript) keeps the game up while it presses through the script, then logs
                    // the bag (tools/autotest.sh waits for that line, and takes a screenshot) 6 s before quitting
                    // (the Path step waited for the script's end: early when it went idle, see FfiMaps.TestScriptDone)
                    if ((RunScript.Value.Length > 0 || PathEntry.Value.Length > 0) && !_scriptDone && Time.unscaledTime - _stepAt >= 3f
                        && (RunScript.Value.Length == 0 || FfiMaps.TestScriptDone))   // without a Path, Hold waits for the script too   // a walk can open a chest or play a scene too
                    {
                        _scriptDone = true;
                        try
                        {
                            var ud = Last.Management.UserDataManager.Instance();
                            var veh = new List<string>();
                            foreach (var v in ud.OwnedTransportationList)
                                if (v != null && v.Enable) veh.Add($"{v.Id}@{v.MapId} {v.Position}");
                            L($"after the script: {StartItems.Summary()}; gil {ud.OwendGil}; vehicles [{string.Join("; ", veh)}]; party at map {CurMap()} {(_player != null ? _player.GetEntityPosition().ToString() : "-")}");
                            if (_player != null)
                            {
                                var pp = _player.GetEntityPosition();
                                var near = new List<string>();
                                foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEntity>())
                                {
                                    if (e == null) continue;
                                    UnityEngine.Vector3 ep;
                                    try { ep = e.GetEntityPosition(); } catch { continue; }   // some map objects have no position
                                    if (Math.Abs(ep.x - pp.x) < 400 && Math.Abs(ep.y - pp.y) < 400) near.Add($"{e.name} {e.GetType().Name} {ep}");
                                }
                                L($"entities near the party: {string.Join(" | ", near)}");
                            }
                        }
                        catch (Exception e) { L($"after the script: {e.Message}"); }
                    }
                    if (RunScript.Value.Length > 0 && PathEntry.Value.Length == 0 && !_scriptDone) break;   // a script test: until the script is over
                    if (_scriptDone && _scriptDoneAt < 0f) _scriptDoneAt = Time.unscaledTime;
                    if (Time.unscaledTime - _stepAt >= Math.Max(Hold.Value, (RunScript.Value.Length > 0 || PathEntry.Value.Length > 0) ? 9f : 0f)
                        && (_scriptDoneAt < 0f || Time.unscaledTime - _scriptDoneAt >= 6f)) Finish();
                    break;
            }
        }
        catch (Exception e)
        {
            Result("failed: exception " + e.Message);
            Plugin.L.LogError("[AUTOTEST] " + e);
        }
    }

    // Main menu: menu key at 1 s, music logged at 4 s (open), cancel at 5 s, result at 8 s (closed).
    private int _menuPhase;
    private void MenuViewStep()
    {
        float t = Time.unscaledTime - _stepAt;
        var keys = MainMenuKeys.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (keys.Length > 0)
        {
            if (_menuPhase == 0 && t > 1f) { _menuPhase = 1; GameInput.Hold(Il2CppSystem.Input.Key.Menu, "menu", 0.15f); L("menukeys: menu key"); }
            int k = (int)((t - 3f) / 0.8f);       // one key every 0.8 s from 3 s
            if (_menuPhase >= 1 && k >= 0 && k < keys.Length && _menuPhase - 1 == k)
            {
                _menuPhase++;
                if (Enum.TryParse<MenuCommandId>(keys[k], out var cmd) && keys[k].Length > 2)
                {
                    // a main-menu command by name (Job, Ability, Magic, ...): opened directly, never by walking the cursor
                    var mm = UnityEngine.Object.FindObjectOfType<Last.UI.KeyInput.MainMenuController>();
                    if (cmd == MenuCommandId.Save || cmd == MenuCommandId.Load || mm == null) L($"menukeys: {keys[k]} refused");
                    else { mm.ShowBySpecifiedCommandId(cmd, null); L($"menukeys: opened {cmd}"); }
                }
                else if (keys[k] == "Wait") { }   // a beat for a window to open
                else
                {
                    // "Down1": exactly one step (one frame; auto mode is a key-down every frame)
                    bool one = keys[k].EndsWith("1");
                    string key = one ? keys[k][..^1] : keys[k];
                    GameInput.Hold(GameInput.ByName(key), key, one ? 0.01f : 0.12f);
                    L($"menukeys: {keys[k]}");
                }
            }
            if (t > 3f + keys.Length * 0.8f + 2.5f) Result($"menukeys: {string.Join(",", keys)} pressed");
            return;
        }
        if (_menuPhase == 0 && t > 1f) { _menuPhase = 1; GameInput.Hold(Il2CppSystem.Input.Key.Menu, "menu", 0.15f); L("openmenu: menu key"); }
        if (_menuPhase == 1 && t > 4f) { _menuPhase = 2; L($"openmenu: open, {FfiMusic.Playing()}"); GameInput.Hold(Il2CppSystem.Input.Key.Cancel, "cancel", 0.15f); }
        if (_menuPhase == 2 && t > 5.5f) { _menuPhase = 3; GameInput.Hold(Il2CppSystem.Input.Key.Cancel, "cancel", 0.15f); }
        if (_menuPhase == 3 && t > 8f) Result("openmenu: closed again");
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

    // Tests never save: every save path refuses while a self-test runs.
    private static void PatchNoSave()
    {
        var h = new HarmonyLib.Harmony("ffv.ff1mod.autotest.nosave");
        foreach (var m in typeof(Last.Management.SaveSlotManager).GetMethods())
            if (m.Name == "Save" || m.Name == "SaveSlot")
                h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(AutoTest).GetMethod(nameof(NoSave), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)));
    }
    private static bool NoSave()
    {
        Plugin.L.LogWarning("[AUTOTEST] save refused (tests never save)");
        return false;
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
        Plugin.L.LogInfo($"[AUTOTEST] RESULT {what} || {FfiMusic.Playing()}");
        Go(Step.Hold);
    }

    private float _scriptDoneAt = -1f;
    private bool _scriptDone;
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
    private int _menuPressed;
    private float _lastKeyAt;
    private int _newGameTries;

    private bool _titleLoad;
    private void TitleStep()
    {
        if (Time.unscaledTime - _stepAt > 120f) { Result("failed: title menu not reached in 120 s"); return; }
        if (NewGameFlow.Active) { Go(Step.PartyMenu); return; }
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        if (_titleLoad && !SceneManager.GetSceneByName("TitleScreen").isLoaded) { L("SaveCheck: the title is gone"); Go(Step.Loading); return; }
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
        if (SaveCheck.LoadAtTitle && _titleLoad) { SaveCheck.TitleKeys(_title); return; }
        if (TitleConfig.Value && st != "None")   // "press any button" first (below), then the config window
        {
            if (st == "Select") { L("TitleConfig: title state -> Config"); _title.stateMachine.Change(Last.UI.KeyInput.TitleWindowController.State.Config); }
            return;
        }
        if (st == "Select" && SaveCheck.LoadAtTitle)
        {
            L("SaveCheck: load a kept save through the title's Load");
            SaveCheck.LoadFromFile();
            _titleLoad = true;
            return;
        }
        if (st == "Select")
        {
            // the menu's own New Game command first; with a save present (cursor on Load Game) that call
            // does nothing (seen 2026-12-10), so from the second try switch the title state directly
            if (_newGameTries++ == 0)
            {
                var act = _title.commandController?.OnKeyAction;
                if (act == null) { _newGameTries = 0; return; }
                L("New Game");
                act.Invoke(TitleCommandId.NewGame);
            }
            else
            {
                L("New Game (title state -> NewGame)");
                _title.stateMachine.Change(Last.UI.KeyInput.TitleWindowController.State.NewGame);
            }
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
        if (_keys.Count == 0 && _menuPressed == 0 && Time.unscaledTime - _stepAt < 1f)
        {
            if (!string.IsNullOrWhiteSpace(MenuKeys.Value))
            {
                // MenuKeys: press these instead, then stop on the screen they lead to
                // a last key "Go" plays the keys and carries on into the game instead of stopping
                var names = MenuKeys.Value.Split(',');
                bool go = names[^1].Trim().Equals("Go", StringComparison.OrdinalIgnoreCase);
                foreach (var name in go ? names[..^1] : names)
                    if (Enum.TryParse<MenuKey>(name.Trim(), true, out var mk)) _keys.Enqueue(mk);
                    else L($"menu key '{name}' unknown");
                if (!go) MenuShot.Value = _keys.Count;
            }
            else
                foreach (var k in new[] { MenuKey.Done, MenuKey.Confirm, MenuKey.Suggest, MenuKey.Done, MenuKey.Left, MenuKey.Confirm }) _keys.Enqueue(k);
        }
        // MenuShot = n >= 0: stop after n of those keys (0 main screen, 1 name error popup, 3 names filled,
        // 4 start popup) and give the result there, for a screenshot of the party screen
        if (MenuShot.Value >= 0 && _menuPressed >= MenuShot.Value)
        {
            if (Time.unscaledTime - _lastKeyAt > 1.5f) Result($"menu after {_menuPressed} keys");
            return;
        }
        if (Time.unscaledTime < _next || _keys.Count == 0) return;
        _next = Time.unscaledTime + 0.4f;
        var key = _keys.Dequeue();
        L($"menu key {key}");
        MenuInput.Inject(key);
        _menuPressed++;
        _lastKeyAt = Time.unscaledTime;
    }

    // ---- 3. map ----
    private void LoadStep()
    {
        float t = Time.unscaledTime - _stepAt;
        var tm = Last.Map.MapLoadProcessor.Instance?.taskMachine;
        int running = tm?.runningTaskList?.Count ?? -1;
        var fieldMap = Field.Map;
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
        // FFI's opening plays first (Opening.cs): wait for it; SkipOpeningAt presses Skip after that many seconds
        if (Opening.Playing && SkipOpeningAt.Value > 0 && Opening.Since() >= SkipOpeningAt.Value && !_skipSent)
        {
            _skipSent = true;
            L($"opening: skip pressed after {Opening.Since():F1} s");
            MenuInput.Inject(MenuKey.Done);
        }
        bool ready = map && _player != null && running <= 0 && init && !loading && !Opening.Playing && !Opening.Busy();
        if (ready)
        {
            if (_readySince < 0f) _readySince = Time.unscaledTime;
            if (Time.unscaledTime - _readySince >= 1f)
            {
                var pos = _player.GetEntityPosition();
                string loaded = $"loaded map={CurMap()} pos=({pos.x:F0},{pos.y:F0}) after {t:F1} s; {Gps()}; {StartEquipment.Summary()}; {StartItems.Summary()}";
                if (Walk.Value) { L(loaded); _fieldMap = fieldMap; Go(Step.Walk); }
                else if (!string.IsNullOrEmpty(PathEntry.Value)) { L(loaded); _pathFrom = CurMap(); Go(Step.Path); }
                else if (Battle.Value > 0) { L(loaded); _fieldMap = fieldMap; Go(Step.Battle); }
                else if (OpenMap.Value) { L(loaded); Go(Step.MapView); }
                else if (OpenMenu.Value) { L(loaded); Go(Step.MenuView); }
                else Result(loaded);
            }
            return;
        }
        _readySince = -1f;
        // the opening (about 2 minutes) gets its own allowance
        if (t < Timeout.Value + (Opening.Playing || Opening.EndedAgo() < 30f ? 300f : 0f)) return;
        var names = new List<string>();
        if (tm?.runningTaskList != null) foreach (var x in tm.runningTaskList) names.Add(Describe(x));
        string where = _player != null ? $"({_player.GetEntityPosition().x:F0},{_player.GetEntityPosition().y:F0})" : "-";
        Result($"stuck after {t:F0} s: map={CurMap()} fieldMap={map} player={_player != null} pos={where} " +
               $"init={init} loadingScreen={loading} taskMachine={(tm == null ? "none" : running.ToString())} tasks [{string.Join(", ", names)}]");
    }

    // a map-load task: its type plus the method its handler runs (and argument types for params tasks)
    private static string Describe(Last.Management.ITask t)
    {
        if (t == null) return "null";
        var o = new Il2CppSystem.Object(t.Pointer);
        string name = o.GetIl2CppType().Name;
        try
        {
            var a = o.TryCast<Last.Management.ActionTaskProcess>();
            if (a?.handler != null) return $"{name}:{a.handler.Method?.DeclaringType?.Name}.{a.handler.Method?.Name}";
            var p = o.TryCast<Last.Management.ParamsActionTaskProcess>();
            if (p?.handler != null)
            {
                var args = new List<string>();
                if (p.args != null) foreach (var x in p.args) args.Add(x == null ? "null" : $"{x.GetIl2CppType().Name}={x.ToString()}");
                return $"{name}:{p.handler.Method?.DeclaringType?.Name}.{p.handler.Method?.Name}({string.Join(",", args)})";
            }
        }
        catch (Exception e) { return name + ":?" + e.Message; }
        return name;
    }

    // EnemyHpPercent in a script's battle: once per battle, each enemy's HP to that % of its maximum
    private static bool _hpSet;
    private static void EnemyHp()
    {
        int pct = EnemyHpPercent?.Value ?? 0;
        if (pct <= 0) return;
        var bp = Last.Battle.BattlePlugManager.instance;
        var list = bp?.BattleStatusControl?.BattleStatusControlInfo?.BattleEnemyDatasList;
        if (bp == null || !bp.isBattle || list == null || list.Count == 0) { _hpSet = false; return; }
        if (_hpSet) return;
        _hpSet = true;
        foreach (var e in list)
        {
            var p = e?.BattleUnitDataInfo?.Parameter;
            if (p != null) p.CurrentHP = Math.Max(1, p.ConfirmedMaxHp() * pct / 100);
        }
        L($"battle: {list.Count} enemies at {pct}% HP");
    }

    // ---- 4. battle ----
    private global::FieldMap _fieldMap;
    private bool _encountSent;
    private float _enemiesSince = -1f;

    private void BattleStep()
    {
        float t = Time.unscaledTime - _stepAt;
        if (!_encountSent)
        {
            if (t < 1f) return;
            _encountSent = true;
            var party = Last.Data.Master.MasterManager.Instance.GetData<Last.Data.Master.MonsterParty>(Battle.Value);
            if (party == null) { Result($"battle failed: no monster_party {Battle.Value}"); return; }
            var fc = _fieldMap != null ? _fieldMap.fieldController : null;
            if (fc == null) { Result("battle failed: no FieldController"); return; }
            L($"encounter party {Battle.Value}");
            fc.Last_Map_IMapEncounter_ExcuteEncount(party, 0);
            return;
        }
        var bp = Last.Battle.BattlePlugManager.instance;
        var list = bp?.BattleStatusControl?.BattleStatusControlInfo?.BattleEnemyDatasList;
        int n = list?.Count ?? 0;
        if (n > 0 && bp.isBattle)
        {
            if (_enemiesSince < 0f) { _enemiesSince = Time.unscaledTime; L($"battle up: {n} enemies"); }
            if (Time.unscaledTime - _enemiesSince >= 3f)
            {
                L($"battle party={Battle.Value} after {t:F1} s: {Enemies(list)}");
                _battleText = Enemies(list);
                if (EnemyHpPercent.Value > 0)
                    foreach (var e in list)
                    {
                        var p = e?.BattleUnitDataInfo?.Parameter;
                        if (p != null) p.CurrentHP = Math.Max(1, p.ConfirmedMaxHp() * EnemyHpPercent.Value / 100);
                    }
                if (EnemyHpPercent.Value > 0) L($"enemy HP set to {EnemyHpPercent.Value}%");
                Go(Step.Watch);
                return;
            }
        }
        if (t > Timeout.Value)
            Result($"battle failed after {t:F0} s: isBattle={bp?.isBattle} enemies={n}");
    }

    // ---- 4b. walk until a random encounter ----
    // PATH: hold each direction for its seconds, then wait for the map to settle and report where the party is
    private int _pathAt;
    private float _pathNext, _pathSettle = -1f;
    private string _pathFrom = "", _pathLog = "";
    private void PathStep()
    {
        var parts = PathEntry.Value.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (Time.unscaledTime < _pathNext) return;
        if (RunScript.Value.Length > 0 && !FfiMaps.TestScriptDone) return;   // a script test walks after the script
        if (_pathAt < parts.Length)
        {
            var kv = parts[_pathAt++].Split(':');
            float secs = kv.Length > 1 && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 1f;
            bool wait = kv[0].Trim() == "Wait";                // Wait:s = no key for s seconds (menus, shops)
            var key = wait ? null : GameInput.ByName(kv[0].Trim());
            if (key == null && !wait) { Result($"path: unknown key {kv[0]}"); return; }
            string at = $"map {CurMap()} pos {(_player != null ? _player.GetEntityPosition().ToString() : "-")}";
            _pathLog += $" | {at}, then {kv[0]} {secs}s";
            if (!wait) GameInput.Hold(key, kv[0], secs);
            _pathNext = Time.unscaledTime + secs + 0.3f;
            return;
        }
        // done walking: wait until a map load (if any) has finished
        if (_pathSettle < 0f) _pathSettle = Time.unscaledTime;
        bool loading = LoadingVisible();
        if (loading) { _pathSettle = Time.unscaledTime; return; }
        if (Time.unscaledTime - _pathSettle < 4f) return;
        _player = null;      // a map change makes a new player object
        foreach (var p in Resources.FindObjectsOfTypeAll<Last.Entity.Field.FieldPlayer>())
            if (p != null && p.gameObject.scene.IsValid()) { _player = p; break; }
        Result($"path: map {_pathFrom} -> {CurMap()} pos {(_player != null ? _player.GetEntityPosition().ToString() : "-")}; party hp {FieldHp()}{_pathLog}");
    }

    private int _walkDir;
    private float _nextTurn;
    private Vector3 _lastPos;
    private void WalkStep()
    {
        float t = Time.unscaledTime - _stepAt;
        var bp = Last.Battle.BattlePlugManager.instance;
        if (bp != null && bp.isBattle)
        {
            GameInput.Release();
            L($"encounter after {t:F1} s: party {bp.MonsterParty?.Id}");
            _encountSent = true;          // BattleStep then waits for the enemies like a forced battle
            Go(Step.Battle);
            return;
        }
        if (t > 120f) { GameInput.Release(); Result($"walk: no encounter in 120 s (pos {(_player != null ? _player.GetEntityPosition().ToString() : "-")})"); return; }
        if (Time.unscaledTime >= _nextTurn)
        {
            _nextTurn = Time.unscaledTime + 1.5f;
            Vector3 pos = _player != null ? (Vector3)_player.GetEntityPosition() : Vector3.zero;
            if (_walkDir > 0) L($"walk: pos {pos} (moved {(pos - _lastPos).magnitude:F0}); {EncounterHere()}");
            else { L("walk: " + EncounterRows()); L("walk: " + EncounterBuilt()); }
            _lastPos = pos;
            _walkDir++;
            // first south (away from the start town: FFI has no encounters right at Corneria's gate), then
            // back and forth west / east over open ground
            var (key, label) = _walkDir <= 2 ? (Il2CppSystem.Input.Key.Down, "down")
                : (_walkDir % 2 == 1) ? (Il2CppSystem.Input.Key.Left, "left") : (Il2CppSystem.Input.Key.Right, "right");
            GameInput.Hold(key, label, 1.5f);
        }
    }

    // what FFV's encounter lookup gives for the player's tile (monster set id, or none)
    private string EncounterHere()
    {
        try
        {
            var fc = _fieldMap != null ? _fieldMap.fieldController : null;
            if (fc == null || _player == null) return "encounter ?";
            var info = fc.GetEncountInfo(_player, false);
            return info == null ? "encounter info none" : $"monster set {(info.Table == null ? "none" : info.Table.MonsterSetId.ToString())}";
        }
        catch (Exception e) { return "encounter error " + e.Message; }
    }

    // what FFV built from the map's encount_grid: per grid cell a table (monster set) or none
    private string EncounterBuilt()
    {
        try
        {
            var model = _fieldMap?.mapManager?.CurrentMapModel;
            var ae = model?.Attribute?.EncountData;
            if (ae == null) return "built: no AttributeEncount";
            var cells = ae.EncountCells;
            var sets = new List<string>();
            int nonNull = 0;
            if (cells != null)
                for (int i = 0; i < cells.Length; i++)
                    if (cells[i] != null) { nonNull++; if (sets.Count < 10) sets.Add($"{i}:{cells[i].MonsterSetId}"); }
            var cd = ae.CellDatas;
            var cdSample = new List<string>();
            if (cd != null) for (int i = 0; i < cd.Length && cdSample.Count < 8; i += Math.Max(1, cd.Length / 8)) cdSample.Add(cd[i].ToString());
            return $"built: grid {ae.GridWidth}x{ae.GridHeight} map {ae.MapWidth}x{ae.MapHeight} start ({ae.StartPointX},{ae.StartPointY}); " +
                   $"cells {cells?.Length ?? -1} ({nonNull} with a table: {string.Join(" ", sets)}); cellDatas {cd?.Length ?? -1} [{string.Join(" ", cdSample)}]";
        }
        catch (Exception e) { return "built ? " + e.Message; }
    }

    // the master rows behind map 1001's encounters, as FFV sees them now
    private static string EncounterRows()
    {
        try
        {
            var mm = Last.Data.Master.MasterManager.Instance;
            var map = mm.GetData<Last.Data.Master.Map>(Last.Management.UserDataManager.Instance().CurrentMapId);
            var grid = map != null ? mm.GetData<Last.Data.Master.EncountAreaGrid>(map.EncountAreaGridId) : null;
            int found = 0, n1144 = 0, set = 0;
            foreach (var kv in mm.GetList<Last.Data.Master.EncountArea>())
            {
                if (kv.Value.EncountAreaGridNumber >= 1000) found++;
                if (kv.Value.EncountAreaGridNumber == 1144) { n1144 = kv.Key; set = kv.Value.Foot07MonsterSet; }
            }
            var ms = set > 0 ? mm.GetData<Last.Data.Master.MonsterSet>(set) : null;
            var loaded = new List<string>();
            foreach (var kv in Last.Management.ResourceManager.Instance.completeAssetDic)
                if (kv.Key.Contains("encount_grid"))
                {
                    var ta = kv.Value?.TryCast<TextAsset>();
                    string txt = ta?.text ?? "";
                    int i = txt.IndexOf("\"cells\"");
                    loaded.Add($"{kv.Key} [{(i >= 0 ? txt.Substring(i, Math.Min(40, txt.Length - i)) : "?")}]");
                }
            return $"encount_grid assets: {string.Join(" | ", loaded)}; map grid {map?.EncountAreaGridId} base {grid?.BaseNumber}; areas >=1000: {found}; area 1144 = row {n1144} foot07 set {set} ({(ms == null ? "missing" : "party " + ms.MonsterSet1)})";
        }
        catch (Exception e) { return "rows ? " + e.Message; }
    }

    // ---- 5. watch the battle: press Confirm now and then (the party attacks), let the AI act ----
    private string _battleText = "";
    private float _nextPress;
    private int _battleKey;

    private void WatchStep()
    {
        float t = Time.unscaledTime - _stepAt;
        var bp = Last.Battle.BattlePlugManager.instance;
        bool over = bp == null || !bp.isBattle;
        if (t >= BattleWatch.Value || over)
        {
            GameInput.Release();
            var acts = new List<string>();
            foreach (var kv in BattleLog.Counts) acts.Add($"{kv.Key} x{kv.Value}");
            Result($"battle party={Battle.Value}: {_battleText} || watched {t:F0} s, battle {(over ? "over" : "running")}; party {PartyHp()} || acts: {string.Join("; ", acts)}");
            return;
        }
        if (PartyRefill.Value)
        {
            var pl = bp.BattleStatusControl?.BattleStatusControlInfo?.BattlePlayerDatasList;
            if (pl != null) foreach (var x in pl) { var q = x?.BattleUnitDataInfo?.Parameter; if (q != null && q.CurrentHP > 0) q.CurrentHP = q.ConfirmedMaxHp(); }
        }
        if (Time.unscaledTime >= _nextPress)
        {
            _nextPress = Time.unscaledTime + 0.7f;
            if (BattleKeys.Value.Length == 0) GameInput.Hold(Il2CppSystem.Input.Key.Action, "confirm", 0.12f);
            else
            {
                var keys = BattleKeys.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (_battleKey < keys.Length)
                {
                    string k = keys[_battleKey++];
                    if (!k.Equals("wait", StringComparison.OrdinalIgnoreCase)) GameInput.Hold(GameInput.ByName(k), k, 0.12f);
                    Plugin.L.LogInfo($"[AUTOTEST] battle key {k}");
                }
            }
        }
    }

    private static string PartyHp()
    {
        var list = Last.Battle.BattlePlugManager.instance?.BattleStatusControl?.BattleStatusControlInfo?.BattlePlayerDatasList;
        if (list == null) return "?";
        var hp = new List<string>();
        foreach (var p in list) { var q = p?.BattleUnitDataInfo?.Parameter; if (q != null) hp.Add($"{q.CurrentHP}/{q.ConfirmedMaxHp()}"); }
        return string.Join(" ", hp);
    }

    private static string Enemies(Il2CppSystem.Collections.Generic.List<Last.Battle.BattleEnemyData> list)
    {
        var msg = Last.Management.MessageManager.Instance;
        var parts = new List<string>();
        foreach (var e in list)
        {
            try
            {
                var m = e.MonsterMaster;
                var p = e.BattleUnitDataInfo?.Parameter;
                string name = msg != null && m != null ? msg.GetMessage(m.MesIdName) : "?";
                parts.Add($"{name} #{m?.Id} hp {p?.CurrentHP}/{p?.ConfirmedMaxHp()} asset {m?.MonsterAssetId} ai {m?.ScriptId}");
            }
            catch (Exception x) { parts.Add("? " + x.Message); }
        }
        var sprites = new List<string>();
        // what draws each enemy: its EntityMeshRenderer's sprite
        foreach (var be in UnityEngine.Object.FindObjectsOfType<Last.Battle.BattleEnemyEntity>())
        {
            if (be == null) continue;
            var sp = be.CharacterSR != null ? be.CharacterSR.sprite : null;
            sprites.Add(sp != null ? $"{sp.name} {sp.rect.width}x{sp.rect.height}" : $"{be.name}: none");
        }
        return string.Join("; ", parts) + " | sprites " + string.Join(", ", sprites);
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
