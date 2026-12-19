using System;
using Last.Interpreter;
using UnityEngine;

namespace FFV.FF1Mod;

// A Skip key for FFI's story scenes (issue #9), like the opening's (Opening.cs). FFV's engine has its own skip
// (SetEventSkipMode), but it jumps to a hand-made replacement script per scene. This one fast-forwards instead:
// the scene still runs every instruction (flags, items, map changes, crystals), only faster, with its messages
// closed as they come. So no scene can lose a side effect.
// - FfiScripts.Remap turns the first instruction (Nop "Main") of each story scene into the system call
//   "ffv.ff1mod scene" (Mark). A scene here is sc_e_* with a message, not the opening sc_e_0001 (its own skip)
//   and not the two scenes with a Select (an auto-press would answer the question). The bridge prologue
//   (sc_e_0006_1) has no message but its own text call: it counts too, and FfiPrologue ends its text on Fast.
// - While a scene plays, the key bar shows Skip (Done: Tab / Triangle / Y). Pressing it sets Time.timeScale to
//   Speed and presses Action every 0.12 s (GameInput.Hold) to close messages.
// - A battle, shop, menu or name entry stops the fast-forward (never skipped); Skip shows again after it.
// - The scene ends when its interpreter sleeps (the script exited) and the player has control (MainGame state
//   Player): time goes back to normal. Action is pressed only while the scene's script runs.
internal static class FfiSceneSkip
{
    internal const string Call = "ffv.ff1mod scene";
    private const float Speed = 6f, PressEvery = 0.12f, EndAfter = 0.5f;

    private static bool _scene, _fast;
    internal static bool Fast => _fast;
    private static float _playerSince = -1f, _press, _began;
    private static MainCore _core;
    private static string _coreLog = "";
    private static GameObject _go;
    private static KeyBar _keys;

    // the scene scripts: their first instruction is replaced by the call (FfiScripts.Remap)
    internal static bool IsScene(string name, System.Text.Json.Nodes.JsonArray ms)
    {
        if (!name.StartsWith("sc_e_") || name == "sc_e_0001") return false;
        bool msg = false;
        foreach (var m in ms)
        {
            string mn = (string?)m?["mnemonic"] ?? "";
            if (mn == "Select") return false;
            if (mn == "Msg" || mn == "MsgFunfare") msg = true;
            if (mn == "SysCall" && (string?)m?["operands"]?["sValues"]?[0] == FfiPrologue.CallName) msg = true;
        }
        return msg && ms.Count > 0 && (string?)ms[0]?["mnemonic"] == "Nop";
    }

    internal static int Mark(MainCore mc)
    {
        if (Opening.Playing) return Core.Next;      // the opening has its own skip
        if (!_scene) Plugin.L.LogInfo("[SKIP] scene starts: Skip shown");
        _scene = true;
        _core = mc;
        _began = Time.unscaledTime;
        _playerSince = -1f;
        return Core.Next;
    }

    // the scene's interpreter is still running: Ready while it runs, Sleep once it exits (the Player state shows
    // up mid-scene too: an NPC's talk script, as the pirates', keeps Player through its messages and waits)
    internal static bool Running
    {
        get
        {
            try { return _core != null && !_core.IsSleep; }
            catch { return false; }
        }
    }

    // every frame (WorldMap.Tick, which runs during events)
    internal static void Tick()
    {
        try { TickInner(); }
        catch (Exception e) { if (_errors++ < 3) Plugin.L.LogError("[SKIP] tick: " + e); }
    }
    private static int _errors;

    private static void TickInner()
    {
        if (GameInput.Holding == "skip") GameInput.Tick();   // our presses end on time (AutoTest's tick is test-only)
        if (!_scene) return;
        float t = Time.unscaledTime;
        string state = State();
        if (AutoTest.On && _core != null)
        {
            string c;
            try { c = $"{state} sleep {_core.IsSleep} awake {_core.IsAwake} ready {_core.IsReady} halt {_core.IsHalt} pc {_core.programCounter.currentAddress}"; }
            catch (Exception e) { c = "core: " + e.Message; }
            if (c != _coreLog) { _coreLog = c; Plugin.L.LogInfo("[SKIP] test: " + c); }
        }
        if (state == "Player")
        {
            if (_playerSince < 0f) _playerSince = t;
            if (t - _playerSince > EndAfter && t - _began > 1f && !Running) { End(); return; }
        }
        else _playerSince = -1f;

        // a battle (its own sub scene, or MainGame's Battle state), a shop, the menu, name entry: never skipped
        if (state is "none" or "Battle" or "Shop" or "Menu" or "ChangeName" or "MiniGame" or "GpsMenu" or "GotoTitle")
        {
            if (_fast) { Slow(); Plugin.L.LogInfo($"[SKIP] {state}: back to normal speed"); }
            Bar(false);
            return;
        }
        Bar(!_fast && Running);
        if (!_fast)
        {
            if (!Running) return;
            // test (AutoTest SceneSkip): press Skip 1.5 s into every scene
            if (AutoTest.On && AutoTest.SceneSkip != null && AutoTest.SceneSkip.Value && t - _began > 1.5f) MenuInput.Inject(MenuKey.Done);
            foreach (var ev in MenuInput.Poll())
                if (ev.Key == MenuKey.Done)
                {
                    _fast = true;
                    Plugin.L.LogInfo($"[SKIP] skip pressed ({ev.Source}): fast-forward x{Speed}");
                    break;
                }
            if (!_fast) return;
        }
        if (Time.timeScale > 0f && Time.timeScale != Speed) Time.timeScale = Speed;
        if (Running && t >= _press)
        {
            _press = t + PressEvery;
            GameInput.Hold(Il2CppSystem.Input.Key.Action, "skip", PressEvery / 2f);
        }
    }

    private static void End()
    {
        _scene = false;
        Slow();
        if (GameInput.Holding == "skip") GameInput.Release();
        Bar(false);
        Plugin.L.LogInfo("[SKIP] scene over");
    }

    private static void Slow()
    {
        if (!_fast) return;
        _fast = false;
        if (Time.timeScale > 0f) Time.timeScale = 1f;
    }

    private static string State()
    {
        var cur = Last.Management.SceneManager.Instance?.GetCurrentSubSceneManager();
        var main = cur?.TryCast<Last.Management.SubSceneManagerMainGame>();
        return main != null ? main.GetCurrentState().ToString() : "none";
    }

    // the key bar, bottom of the screen, as the opening's
    private static void Bar(bool on)
    {
        if (on && _go == null)
        {
            var root = MenuUi.Canvas("ffi_scene_skip", out _go);
            UnityEngine.Object.DontDestroyOnLoad(_go);
            _go.GetComponent<Canvas>().sortingOrder = 29000;
            var bg = _go.transform.Find("black");
            if (bg != null) UnityEngine.Object.Destroy(bg.gameObject);
            _keys = new KeyBar(root, 30, 980, 1860, 88);
        }
        if (_go == null) return;
        if (_go.activeSelf != on) _go.SetActive(on);
        if (on) _keys?.Set((MenuKey.Done, "Skip"));
    }
}
