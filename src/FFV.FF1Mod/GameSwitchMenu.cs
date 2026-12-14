using System;
using HarmonyLib;
using Last.UI;
using Last.UI.KeyInput;
using UnityEngine;
using UnityEngine.SceneManagement;
using Key = Il2CppSystem.Input.Key;

namespace FFV.FF1Mod;

// The title's Options gets a "Game" row (FINAL FANTASY / FINAL FANTASY V) that sets [Game] Current
// (GameContext; it applies the next time the game starts: the row reads "Game (after restart)" until then). Nothing of FFV's is replaced: the row is a copy of the BGM Type row (a Left/Right choice) with
// its own data object and a command type FFV doesn't use (GameRowType), put right after BGM Type. Left/Right on
// it moves the choice the game's own way; Sync applies it. Title only: a game is chosen before New Game / Load.
internal static class GameSwitchMenu
{
    private const ConfigCommandType GameRowType = (ConfigCommandType)1001;
    private static readonly string[] Names = { "FINAL FANTASY", "FINAL FANTASY V" };
    private static ConfigCommandController? _row;
    private static ConfigActualDetailsControllerBase? _window;

    internal static void Patch(Harmony h)
    {
        var t = typeof(ConfigActualDetailsControllerBase);
        foreach (var name in new[] { "SetCommandNameList", "SetCommandUseType", "SetDropDownItemList" })
            h.Patch(AccessTools.Method(t, name), prefix: new HarmonyMethod(typeof(GameSwitchMenu), nameof(SkipOurs)));
    }

    private static bool Ours(ConfigCommandController c)
    {
        try { return c != null && c.ConfigCommandsData != null && c.ConfigCommandsData.ConfigCommandType == GameRowType; }
        catch { return false; }
    }

    // FFV's per-row setup doesn't know our type: skip it for our row
    private static bool SkipOurs(ConfigCommandController __0) => !Ours(__0);

    // Left / Right on an arrow row: FFV moves the row's choice (TargetIndex and its text) the generic way, then applies
    // it per row type, which ours isn't. While the window is open the choice is read every frame and applied here.
    private static void Sync()
    {
        int i;
        try { i = _row!.TargetIndex; } catch { return; }
        string want = i <= 0 ? "FFI" : "FFV";
        if (GameContext.Setting.Value == want) return;
        GameContext.Setting.Value = want;   // BepInEx writes the cfg file
        Show(_row!);
        Plugin.L.LogInfo($"[GAMEMENU] game -> {GameContext.Saved} (Options; this session stays {GameContext.Current})");
    }

    // the saved choice; the running game is the one the session started with (GameContext): until a restart the
    // row says so
    private static void Show(ConfigCommandController row)
    {
        int i = GameContext.Saved == GameId.FFI ? 0 : 1;
        row.SetTargetIndex(i);
        row.SetArrowChangeText(Names[i]);
        row.SetNameText(GameContext.Saved == GameContext.Current ? "Game" : "Game (after restart)");
        try { row.UpdateArrow(); } catch { }
    }

    // test (AutoTest TitleConfig): Down x4 onto the row (Language, Display, Font, BGM Type, Game), Right, Left, Up x4,
    // 2 s apart (the setting ends where it started)
    private static float _testAt = -1f;
    private static int _testStep;
    private static readonly (string Name, Key Key)[] TestPlan = { ("Down", Key.Down), ("Down", Key.Down), ("Down", Key.Down), ("Down", Key.Down), ("Right", Key.Right), ("Left", Key.Left),
          ("Up", Key.Up), ("Up", Key.Up), ("Up", Key.Up), ("Up", Key.Up) };
    private static void TestKeys()
    {
        if (!AutoTest.On || !(AutoTest.TitleConfig?.Value ?? false) || _row == null || _testStep > TestPlan.Length) return;
        if (_testAt < 0) { _testAt = Time.unscaledTime + 2f; return; }
        if (Time.unscaledTime < _testAt) return;
        _testAt = Time.unscaledTime + 2f;
        string seen = $"saved {GameContext.Saved}, session {GameContext.Current}, row '{_row.NameText?.text}' = '{_row.GetArrowChangeText()?.text}'";
        if (_testStep == TestPlan.Length) { Plugin.L.LogInfo($"[GAMEMENU] test: done, {seen}"); _testStep++; return; }
        var (name, key) = TestPlan[_testStep++];
        Plugin.L.LogInfo($"[GAMEMENU] test: {name} ({seen})");
        GameInput.Hold(key, "gamemenu", 0.01f);   // auto mode is a key-down every frame: one frame
    }

    internal static void Tick()
    {
        TestKeys();
        if (_window != null && _row != null)
        {
            bool open = false;
            try { open = _window.gameObject.activeInHierarchy && _row.gameObject.activeInHierarchy; } catch { _window = null; _row = null; }
            if (open) { Sync(); return; }
        }
        if (Time.unscaledTime < _nextFind) return;
        _nextFind = Time.unscaledTime + 0.5f;
        if (!SceneManager.GetSceneByName("TitleScreen").isLoaded) return;
        ConfigActualDetailsControllerBase? d = null;
        foreach (var c in Resources.FindObjectsOfTypeAll<ConfigActualDetailsControllerBase>())
            if (c != null && c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy) { d = c; break; }
        if (d == null) return;
        var list = d.CommandList;
        if (list == null || list.Count == 0) return;
        foreach (var r in list) if (Ours(r)) { _window = d; _row = r; Show(r); return; }
        int at = -1;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].ConfigCommandsData != null && list[i].ConfigCommandsData.ConfigCommandType == ConfigCommandType.BgmType) { at = i; break; }
        if (at < 0) return;
        var src = list[at];
        try
        {
            // right after BGM Type, with the other Left/Right choices (the list's first row keeps the cursor)
            var go = UnityEngine.Object.Instantiate(src.gameObject, src.transform.parent);
            go.name = "ffi_game_select";
            go.transform.SetSiblingIndex(src.transform.GetSiblingIndex() + 1);
            var row = go.GetComponent<ConfigCommandController>();
            row.commandsData = new ConfigCommandsData { configCommandType = GameRowType, commandUseType = src.ConfigCommandsData.CommandUseType };
            var names = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var n in Names) names.Add(n);
            row.nameList = names;
            row.SetFocus(false, true);
            Show(row);
            list.Insert(at + 1, row);
            _window = d; _row = row;
            Plugin.L.LogInfo($"[GAMEMENU] 'Game' row added to the title's Options after BGM Type ({list.Count} rows), showing {Names[GameContext.Saved == GameId.FFI ? 0 : 1]}");
        }
        catch (Exception e) { Plugin.L.LogWarning("[GAMEMENU] " + e); }
    }
    private static float _nextFind;

}
