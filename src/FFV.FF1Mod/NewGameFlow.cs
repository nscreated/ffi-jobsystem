using System;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Serial.FF5.UI.KeyInput;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// MO-1: pause after New Game.
// [NewGame] Flow = Off | Config | Menu.
//  Menu: when FFV's stock new-game controller first reaches Select (the New Game click), Begin():
//        - freeze the stock flow with Time.timeScale = 0 (open-ended; no time limit by default),
//        - backdrop like FFI: hide title(Clone)/content_root (logo, "press any button", menu) and show the
//          title's own full-screen black backrgound_image,
//        - show a placeholder screen (MO-5 replaces it) driven by MenuInput (keyboard + pad at timeScale 0).
//        Confirm on the placeholder calls End(): restore timeScale, remove the placeholder, and the stock
//        flow continues exactly as before (MainGame, FieldMap; with StartMap=WorldMap, the world map).
//        The backdrop stays black until the title scenes unload (~1 s), so the title never flashes back.
//  Config (MO-7): at Select, build the party from BepInEx/ff1-party.txt with PartyApply; no hold, no screen
//        (the apply runs inside one frame, before MainGame loads; confirmed timing from MO-2).
// [NewGame] HoldFailsafeSeconds: debug only; 0 = no limit (default). >0 releases automatically.
// No Harmony hooks: the controller is polled (hooking the new-game path spins the CPU).
// Do not run together with [NewGame] Hold=Test (both would freeze the clock).
public class NewGameFlow : MonoBehaviour
{
    public NewGameFlow(IntPtr ptr) : base(ptr) { }

    internal static ConfigEntry<string> Mode;
    internal static ConfigEntry<float> Failsafe;

    // For later modules (MO-7 PartyApply): invoked inside the hold, before / after the release.
    internal static Action OnBegin = null;
    internal static Action OnConfirm = null;

    internal static bool Active { get; private set; }

    private const string TitlePath = "RootObject/menu_canvas/ui_root/notch_root/title(Clone)";

    private NewGameWindowController _ctl;
    private float _nextScan;
    private bool _done;
    private float _begunAt;
    private float _prevScale = 1f;

    private GameObject _overlay;
    private Text _text;
    private int _slot;
    private string _last = "-";
    private int _presses;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("NewGame", "Flow", "Off",
            new ConfigDescription(
                "Off = stock New Game. Config = after New Game, build the party from BepInEx/ff1-party.txt (created with a default party if missing). Menu = after New Game, hold the game on our own screen (placeholder for now) until Confirm, then continue as stock. Do not save while testing.",
                new AcceptableValueList<string>("Off", "Config", "Menu")));
        Failsafe = cfg.Bind("NewGame", "HoldFailsafeSeconds", 0f,
            "Debug only. 0 = the New Game screen waits forever (normal). >0 = release automatically after that many seconds.");
        if (Mode.Value == "Off") return;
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
        BuildPlaceholder();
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
        if (_overlay != null) { Destroy(_overlay); _overlay = null; }
        Time.timeScale = _prevScale <= 0f ? 1f : _prevScale;
        Plugin.L.LogInfo($"[FLOW {Time.realtimeSinceStartup:F3}] End ({why}) after {Time.unscaledTime - _begunAt:F1} s, timeScale={Time.timeScale}");
    }

    private void Tick()
    {
        // Keep the stock flow frozen even if something else touched the clock.
        if (Time.timeScale != 0f) Time.timeScale = 0f;

        float fs = Failsafe.Value;
        if (fs > 0f && Time.unscaledTime - _begunAt >= fs) { End("failsafe"); return; }

        var keys = MenuInput.Poll();
        foreach (var k in keys)
        {
            _presses++;
            _last = $"{k} ({MenuInput.LastSource})";
            Plugin.L.LogInfo($"[FLOW {Time.realtimeSinceStartup:F3}] input {k} from {MenuInput.LastSource}");
            switch (k)
            {
                case MenuKey.Left: if (_slot % 2 == 1) _slot--; break;
                case MenuKey.Right: if (_slot % 2 == 0) _slot++; break;
                case MenuKey.Up: if (_slot >= 2) _slot -= 2; break;
                case MenuKey.Down: if (_slot < 2) _slot += 2; break;
                case MenuKey.Confirm: End("confirm"); return;
            }
        }
        if (keys.Count > 0 || Time.frameCount % 30 == 0) Redraw();
    }

    // ---- visuals ----

    private void Backdrop()
    {
        try
        {
            var title = GameObject.Find(TitlePath);
            if (title == null) { Plugin.L.LogWarning("[FLOW] title(Clone) not found; placeholder draws its own black"); return; }
            var bg = title.transform.Find("backrgound_image");
            var content = title.transform.Find("content_root");
            if (bg != null) bg.gameObject.SetActive(true);
            if (content != null) content.gameObject.SetActive(false);
            Plugin.L.LogInfo($"[FLOW] backdrop: backrgound_image={(bg != null)} content_root hidden={(content != null)}");
        }
        catch (Exception e) { Plugin.L.LogWarning("[FLOW] backdrop failed: " + e.Message); }
    }

    private void BuildPlaceholder()
    {
        _overlay = new GameObject("ff1mod_newgame_placeholder");
        var canvas = _overlay.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        var scaler = _overlay.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;

        // Own black layer under the text, in case the title's backdrop was not found or the stalled stock
        // fade draws above it.
        var bgGo = new GameObject("bg");
        bgGo.transform.SetParent(_overlay.transform, false);
        var bg = bgGo.AddComponent<Image>();
        bg.color = Color.black;
        Stretch(bg.rectTransform);

        var textGo = new GameObject("text");
        textGo.transform.SetParent(_overlay.transform, false);
        _text = textGo.AddComponent<Text>();
        _text.font = GameFont();
        _text.fontSize = 44;
        _text.color = Color.white;
        _text.alignment = TextAnchor.MiddleCenter;
        _text.horizontalOverflow = HorizontalWrapMode.Overflow;
        _text.verticalOverflow = VerticalWrapMode.Overflow;
        Stretch(_text.rectTransform);
        Redraw();
    }

    private void Redraw()
    {
        if (_text == null) return;
        string Slot(int i) => i == _slot ? $"[ Slot {i + 1} ]" : $"  Slot {i + 1}  ";
        string pad = MenuInput.Pad == MenuInput.Layout.None ? "no pad" : $"{MenuInput.PadName} ({MenuInput.Pad} layout)";
        _text.text =
            "NEW GAME  (placeholder, MO-1)\n\n" +
            $"{Slot(0)}     {Slot(1)}\n\n{Slot(2)}     {Slot(3)}\n\n" +
            $"Move: arrows / d-pad / left stick\n" +
            $"Start game: Enter / {MenuInput.ButtonName(MenuKey.Confirm)}\n\n" +
            $"Pad: {pad}\n" +
            $"Last input: {_last}   presses: {_presses}   held {Time.unscaledTime - _begunAt:F0} s";
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Font GameFont()
    {
        try
        {
            var title = GameObject.Find(TitlePath);
            var t = title?.transform.Find("screen_all_root/safe_root/copy_right_root/last_text");
            var txt = t?.GetComponent<Text>();
            if (txt != null && txt.font != null) return txt.font;
        }
        catch { }
        Plugin.L.LogWarning("[FLOW] game font not found; using Arial");
        return Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
