using System;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Serial.FF5.UI.KeyInput;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// New Game flow. [NewGame] Flow = Off | Config | Menu.
//  Menu (MO-1 + MO-5): when FFV's stock new-game controller first reaches Select (the New Game click), Begin():
//        - freeze the stock flow with Time.timeScale = 0 (open-ended; no time limit by default),
//        - backdrop like FFI: hide title(Clone)/content_root (logo, "press any button", menu) and show the
//          title's own full-screen black backrgound_image,
//        - open the FFI-style party screen (PartyMenu; input via MenuInput, works at timeScale 0).
//        On "Start the game with this party? Yes": PartyApply builds the party, then End() restores timeScale
//        and the stock flow continues exactly as before (MainGame, FieldMap; with StartMap=WorldMap, the map).
//        The backdrop stays black until the title scenes unload (~1 s), so the title never flashes back.
//  Config (MO-7): at Select, build the party from BepInEx/ff1-party.txt with PartyApply; no hold, no screen
//        (the apply runs inside one frame, before MainGame loads; confirmed timing from MO-2).
// [NewGame] HoldFailsafeSeconds: debug only; 0 = no limit (default). >0 releases automatically (stock party).
// No Harmony hooks: the controller is polled (hooking the new-game path spins the CPU).
// Do not run together with [NewGame] Hold=Test (both would freeze the clock).
public class NewGameFlow : MonoBehaviour
{
    public NewGameFlow(IntPtr ptr) : base(ptr) { }

    internal static ConfigEntry<string> Mode;
    internal static ConfigEntry<float> Failsafe;

    // Hooks for other modules: invoked inside the hold, at the start / just before the release on Yes.
    internal static Action OnBegin = null;
    internal static Action OnConfirm = null;

    internal static bool Active { get; private set; }

    private const string TitlePath = "RootObject/menu_canvas/ui_root/notch_root/title(Clone)";

    private NewGameWindowController _ctl;
    private float _nextScan;
    private bool _done;
    private float _begunAt;
    private float _prevScale = 1f;
    private PartyMenu _menu;
    private PartyChoice[] _pending;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("NewGame", "Flow", "Menu",
            new ConfigDescription(
                "Off = stock New Game. Config = after New Game, build the party from BepInEx/ff1-party.txt (created with a default party if missing). Menu = after New Game, show the FFI-style party screen (choose classes and names), then start with that party.",
                new AcceptableValueList<string>("Off", "Config", "Menu")));
        Failsafe = cfg.Bind("NewGame", "HoldFailsafeSeconds", 0f,
            "Debug only. 0 = the New Game screen waits forever (normal). >0 = release automatically after that many seconds.");
        if (Mode.Value == "Off" || !GameContext.Ffi) return;   // FFV: the stock New Game
        try { IL2CPPChainloader.AddUnityComponent<NewGameFlow>(); }
        catch (Exception e) { Plugin.L.LogError("[FLOW] could not start: " + e); }
    }

    public void Update()
    {
        try
        {
            if (Active)
            {
                Tick();
                return;
            }
            if (_done) return;
            if (_ctl == null) { FindController(); return; }

            string st;
            try { st = _ctl.stateMachine != null ? _ctl.stateMachine.Current.ToString() : "?"; }
            catch { st = "?"; }
            if (st != "Select") return;
            if (Mode.Value == "Config") { ApplyConfig(); return; }
            Begin();
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[FLOW] error: " + e);
            if (Active) End("error");
        }
    }

    private void ApplyConfig()
    {
        _done = true;
        Plugin.L.LogInfo($"[FLOW {Time.realtimeSinceStartup:F3}] Config: party from {PartyApply.FilePath}");
        NewCharsProbe.BeforeApply();
        PartyApply.Apply(PartyApply.ReadFile());
    }

    private void FindController()
    {
        if (Time.unscaledTime < _nextScan) return;
        _nextScan = Time.unscaledTime + 1f;
        if (!SceneManager.GetSceneByName("TitleScreen").isLoaded) return;
        var all = Resources.FindObjectsOfTypeAll<NewGameWindowController>();
        foreach (var c in all)
        {
            if (c == null || !c.gameObject.scene.IsValid()) continue;   // skip the prefab asset
            _ctl = c;
            Plugin.L.LogInfo($"[FLOW {Time.realtimeSinceStartup:F3}] controller cached: {c.gameObject.name}");
            return;
        }
    }

    // ---- hold ----

    private void Begin()
    {
        Active = true;
        _begunAt = Time.unscaledTime;
        _prevScale = Time.timeScale;
        Time.timeScale = 0f;
        Plugin.L.LogInfo($"[FLOW {Time.realtimeSinceStartup:F3}] Begin: hold at Select (timeScale was {_prevScale})");
        Backdrop();
        if (NewCharacters.On) NewCharacters.Ensure();
        try { _menu = new PartyMenu(MenuUi.GameFont(TitlePath), c => _pending = c); }
        catch (Exception e) { Plugin.L.LogError("[FLOW] party menu failed to open: " + e); End("error"); return; }
        try { OnBegin?.Invoke(); }
        catch (Exception e) { Plugin.L.LogError("[FLOW] OnBegin failed: " + e); }
    }

    private void End(string why)
    {
        if (!Active) return;
        if (why == "confirm")
        {
            try { OnConfirm?.Invoke(); }
            catch (Exception e) { Plugin.L.LogError("[FLOW] OnConfirm failed: " + e); }
        }
        Active = false;
        _done = true;
        _menu?.Destroy();
        _menu = null;
        Time.timeScale = _prevScale <= 0f ? 1f : _prevScale;
        Plugin.L.LogInfo($"[FLOW {Time.realtimeSinceStartup:F3}] End ({why}) after {Time.unscaledTime - _begunAt:F1} s, timeScale={Time.timeScale}");
    }

    private void Tick()
    {
        // Keep the stock flow frozen even if something else touched the clock.
        if (Time.timeScale != 0f) Time.timeScale = 0f;

        float fs = Failsafe.Value;
        if (fs > 0f && Time.unscaledTime - _begunAt >= fs) { End("failsafe"); return; }

        _menu?.Tick();

        if (_pending != null)
        {
            var choices = _pending;
            _pending = null;
            NewCharsProbe.BeforeApply();
            bool ok = PartyApply.Apply(choices);
            if (!ok) Plugin.L.LogWarning("[FLOW] party applied with problems (see [PARTY+] lines); starting anyway");
            End("confirm");
        }
    }

    private void Backdrop()
    {
        try
        {
            var title = GameObject.Find(TitlePath);
            if (title == null) { Plugin.L.LogWarning("[FLOW] title(Clone) not found; the menu draws its own black"); return; }
            var bg = title.transform.Find("backrgound_image");
            var content = title.transform.Find("content_root");
            if (bg != null) bg.gameObject.SetActive(true);
            if (content != null) content.gameObject.SetActive(false);
            Plugin.L.LogInfo($"[FLOW] backdrop: backrgound_image={(bg != null)} content_root hidden={(content != null)}");
        }
        catch (Exception e) { Plugin.L.LogWarning("[FLOW] backdrop failed: " + e.Message); }
    }
}
