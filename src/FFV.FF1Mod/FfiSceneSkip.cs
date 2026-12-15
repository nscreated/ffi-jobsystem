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
//   and not the two scenes with a Select (an auto-press would answer the question).
// - While a scene plays, the key bar shows Skip (Done: Tab / Triangle / Y). Pressing it sets Time.timeScale to
//   Speed and presses Action every 0.12 s (GameInput.Hold) to close messages.
// - A battle, shop, menu or name entry stops the fast-forward (never skipped); Skip shows again after it.
// - The scene ends when the player has control again (MainGame state Player): time goes back to normal. No
//   Action is pressed in the Player state, so the skip never talks to anyone or opens anything.
internal static class FfiSceneSkip
{
    internal const string Call = "ffv.ff1mod scene";
    private const float Speed = 6f, PressEvery = 0.12f, EndAfter = 0.5f;

    private static bool _scene, _fast;
    private static float _playerSince = -1f, _press, _began;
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
        }
        return msg && ms.Count > 0 && (string?)ms[0]?["mnemonic"] == "Nop";
    }

    internal static int Mark(MainCore mc)
    {
        if (Opening.Playing) return Core.Next;      // the opening has its own skip
        if (!_scene) Plugin.L.LogInfo("[SKIP] scene starts: Skip shown");
        _scene = true;
        _began = Time.unscaledTime;
        _playerSince = -1f;
        return Core.Next;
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
        if (state == "Player")
        {
            if (_playerSince < 0f) _playerSince = t;
            if (t - _playerSince > EndAfter && t - _began > 1f) { End(); return; }
        }
        else _playerSince = -1f;

        // a battle (its own sub scene, or MainGame's Battle state), a shop, the menu, name entry: never skipped
        if (state is "none" or "Battle" or "Shop" or "Menu" or "ChangeName" or "MiniGame" or "GpsMenu" or "GotoTitle")
        {
            if (_fast) { Slow(); Plugin.L.LogInfo($"[SKIP] {state}: back to normal speed"); }
            Bar(false);
            return;
        }
        Bar(!_fast && state != "Player");
        if (!_fast)
        {
            if (state == "Player") return;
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
        if (state != "Player" && t >= _press)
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
