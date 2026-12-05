using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Serial.FF5.UI.KeyInput;

namespace FFV.FF1Mod;

// Mode: Off | Log | Test.
// Log : cache the stock new_game controller, log every state/fade change with a
//       timestamp and the owned-character count. Changes nothing.
// Test: as Log, and the first time the state becomes Select, freeze Time.timeScale for
//       3 s (restored by unscaled time; hard failsafe at 10 s).
// OnSelectReached is invoked once (before any freeze) when the state first becomes Select.
// No Harmony hooks. The controller is searched for only while TitleScreen is loaded,
// once per second, until found.
public class NewGameHold : MonoBehaviour
{
    public NewGameHold(IntPtr ptr) : base(ptr) { }

    internal static string Mode = "Off";
    internal static Action OnSelectReached;

    private const float HoldSeconds = 3f;
    private const float FailsafeSeconds = 10f;

    private NewGameWindowController _ctl;
    private string _key = "";
    private float _nextScan;
    private float _holdStart = -1f;
    private float _prevScale = 1f;
    private bool _everHeld;
    private bool _notified;

    private void Update()
    {
        if (Mode == "Off") return;
        try
        {
            if (_holdStart >= 0f)
            {
                float held = Time.unscaledTime - _holdStart;
                if (held >= HoldSeconds) Release(held >= FailsafeSeconds ? "failsafe" : "timer");
            }

            if (_ctl == null)
            {
                FindController();
                return;
            }

            string st = "?";
            try { if (_ctl.stateMachine != null) st = _ctl.stateMachine.Current.ToString(); }
            catch (Exception e) { st = "err:" + e.Message; }

            string key = $"{st} fade={_ctl.fade}";
            if (key == _key) return;
            string prev = _key;
            _key = key;
            Plugin.L.LogInfo($"[HOLD {Time.realtimeSinceStartup:F3}] '{prev}' -> '{key}' timeScale={Time.timeScale} owned={OwnedCount()}");

            if (st == "Select" && !_notified)
            {
                _notified = true;
                try { OnSelectReached?.Invoke(); }
                catch (Exception e) { Plugin.L.LogError($"[HOLD] OnSelectReached failed: {e}"); }
            }

            if (Mode == "Test" && st == "Select" && !_everHeld) Hold();
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[HOLD] error: {e.Message}");
            if (_holdStart >= 0f) Release("error");
        }
    }

    private void FindController()
    {
        if (Time.unscaledTime < _nextScan) return;
        _nextScan = Time.unscaledTime + 1f;
        var sc = SceneManager.GetSceneByName("TitleScreen");
        if (!sc.isLoaded) return;

        var all = Resources.FindObjectsOfTypeAll<NewGameWindowController>();
        for (int i = 0; i < all.Length; i++)
        {
            var c = all[i];
            if (c == null) continue;
            if (!c.gameObject.scene.IsValid()) continue;   // skip the prefab asset
            _ctl = c;
            _key = "";
            Plugin.L.LogInfo($"[HOLD {Time.realtimeSinceStartup:F3}] controller cached: {c.gameObject.name} id={c.GetInstanceID()}");
            return;
        }
    }

    private void Hold()
    {
        _everHeld = true;
        _prevScale = Time.timeScale;
        _holdStart = Time.unscaledTime;
        Time.timeScale = 0f;
        Plugin.L.LogInfo($"[HOLD {Time.realtimeSinceStartup:F3}] HOLD start (timeScale was {_prevScale}) owned={OwnedCount()}");
    }

    private void Release(string why)
    {
        Time.timeScale = _prevScale <= 0f ? 1f : _prevScale;
        _holdStart = -1f;
        Plugin.L.LogInfo($"[HOLD {Time.realtimeSinceStartup:F3}] HOLD release ({why}) timeScale={Time.timeScale} owned={OwnedCount()}");
    }

    private static int OwnedCount()
    {
        try
        {
            var l = Last.Management.UserDataManager.Instance().OwnedCharacterList;
            return l == null ? -1 : l.Count;
        }
        catch { return -2; }
    }
}
