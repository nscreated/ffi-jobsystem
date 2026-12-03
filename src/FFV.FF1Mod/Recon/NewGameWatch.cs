using System;
using System.Text;
using UnityEngine;

namespace FFV.FF1Mod;

// Read-only poller (no hooks). Finds NewGameWindowController instances, including inactive
// ones and the Touch variant, and logs presence, activity, path and state-machine state
// whenever any of that changes. Mode: Off | Log.
public class NewGameWatch : MonoBehaviour
{
    public NewGameWatch(IntPtr ptr) : base(ptr) { }

    internal static string Mode = "Log";
    private float _next;
    private string _last = "";

    private void Update()
    {
        if (Mode != "Log") return;
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        try
        {
            var sb = new StringBuilder();

            var key = Resources.FindObjectsOfTypeAll<Serial.FF5.UI.KeyInput.NewGameWindowController>();
            for (int i = 0; i < key.Length; i++)
            {
                var c = key[i];
                if (c == null) continue;
                string st = "?";
                try { if (c.stateMachine != null) st = c.stateMachine.Current.ToString(); }
                catch (Exception e) { st = "err:" + e.Message; }
                sb.AppendLine($"  KeyInput id={c.GetInstanceID()} active={c.gameObject.activeInHierarchy} fade={c.fade} state={st} path={PathOf(c.gameObject)}");
            }

            var touch = Resources.FindObjectsOfTypeAll<Serial.FF5.UI.Touch.NewGameWindowController>();
            for (int i = 0; i < touch.Length; i++)
            {
                var c = touch[i];
                if (c == null) continue;
                sb.AppendLine($"  Touch    id={c.GetInstanceID()} active={c.gameObject.activeInHierarchy} path={PathOf(c.gameObject)}");
            }

            string now = sb.Length == 0 ? "none" : sb.ToString().TrimEnd();
            if (now == _last) return;
            _last = now;
            Plugin.L.LogInfo($"[NGWATCH {Time.realtimeSinceStartup:F2}] {(now == "none" ? "none" : "\n" + now)}");
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[NGWATCH] error: {e.Message}");
            _next = Time.unscaledTime + 30f;
        }
    }

    private static string PathOf(GameObject go)
    {
        string p = go.name;
        for (var t = go.transform.parent; t != null; t = t.parent) p = t.name + "/" + p;
        return p;
    }
}
