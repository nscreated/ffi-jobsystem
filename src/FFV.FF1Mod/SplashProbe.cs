using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// Recon, log-only. While the Splash scene exists (and 6 s after it unloads) logs what is drawn:
// Splash graphics (dumped once, then on alpha change), then the title(Clone) graphics
// (dumped once, then on alpha change), and the enabled cameras (on change). Changes nothing.
public class SplashProbe : MonoBehaviour
{
    public SplashProbe(IntPtr ptr) : base(ptr) { }

    internal static ConfigEntry<string> Mode;

    private const int MaxLines = 900;
    private int _lines;
    private bool _wasLoaded, _dumpedSplash, _dumpedTitle, _dumpedTs, _capLogged, _errLogged;
    private float _endAt = -1f;
    private float _nextCollect;
    private readonly List<Graphic> _graphics = new();
    private readonly Dictionary<int, string> _sig = new();
    private string _camSig = "";

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "SplashProbe", "Off",
            new ConfigDescription(
                "Log = log what the Splash scene and then the title UI draw (graphic alphas, enabled cameras) from the Splash load until 6 s after it unloads. Read-only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (Mode.Value == "Off") return;
        try { IL2CPPChainloader.AddUnityComponent<SplashProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[SPL] could not start probe: " + e); }
    }

    private void Log(string s)
    {
        if (_lines >= MaxLines)
        {
            if (!_capLogged) { _capLogged = true; Plugin.L.LogInfo("[SPL] line cap reached"); }
            return;
        }
        _lines++;
        Plugin.L.LogInfo($"[SPL {Time.realtimeSinceStartup:F2}] f{Time.frameCount} {s}");
    }

    public void Update()
    {
        try
        {
            float t = Time.realtimeSinceStartup;
            if (t > 45f || _lines >= MaxLines) return;

            var sp = SceneManager.GetSceneByName("Splash");
            bool loaded = sp.IsValid() && sp.isLoaded;
            if (loaded) { _wasLoaded = true; _endAt = -1f; }
            else if (_wasLoaded && _endAt < 0f) { _endAt = t + 6f; Log("Splash scene gone"); }

            bool active = loaded || (_endAt > 0f && t < _endAt);
            if (!active) return;

            if (t >= _nextCollect)
            {
                _nextCollect = t + 0.5f;
                if (loaded) CollectSplash(sp); else CollectTitle();
            }

            ScanGraphics();
            ScanCameras();

            var ts = SceneManager.GetSceneByName("TitleScreen");
            if (!_dumpedTs && ts.IsValid() && ts.isLoaded)
            {
                _dumpedTs = true;
                Log("TitleScreen scene loaded; roots:");
                foreach (var go in ts.GetRootGameObjects())
                    Log($"  root {go.name} active={go.activeSelf} children={go.transform.childCount}");
            }
        }
        catch (Exception e)
        {
            if (!_errLogged) { _errLogged = true; Plugin.L.LogError("[SPL] update failed: " + e); }
        }
    }

    private void CollectSplash(Scene sp)
    {
        _graphics.Clear();
        foreach (var go in sp.GetRootGameObjects())
            foreach (var g in go.GetComponentsInChildren<Graphic>(true))
                _graphics.Add(g);
        if (!_dumpedSplash && _graphics.Count > 0)
        {
            _dumpedSplash = true;
            DumpGraphics("Splash", _graphics);
        }
    }

    private void CollectTitle()
    {
        var ti = GameObject.Find("title_image");
        if (ti == null) return;
        Transform root = ti.transform;
        for (var x = ti.transform.parent; x != null; x = x.parent)
            if (x.name == "title(Clone)") { root = x; break; }
        _graphics.Clear();
        foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            _graphics.Add(g);
        if (!_dumpedTitle && _graphics.Count > 0)
        {
            _dumpedTitle = true;
            DumpGraphics("Title", _graphics);
        }
    }

    private void DumpGraphics(string label, List<Graphic> list)
    {
        Log($"{label} graphics ({list.Count}):");
        int n = 0;
        foreach (var g in list)
        {
            if (g == null) continue;
            if (++n > 40) { Log("  (more not listed)"); break; }
            var col = g.color; var r = g.rectTransform.rect;
            string spr = "";
            var im = g.TryCast<Image>();
            if (im != null && im.sprite != null) spr = " sprite=" + im.sprite.name;
            Log($"  {Path(g.transform)} en={g.enabled} act={g.gameObject.activeInHierarchy} col=({R(col.r)},{R(col.g)},{R(col.b)},{R(col.a)}) size={r.width:F0}x{r.height:F0}{spr}");
            if (n == 1)
            {
                var c = g.canvas;
                if (c != null)
                {
                    var rc = c.rootCanvas;
                    Log($"  root canvas {Path(rc.transform)} mode={rc.renderMode} order={rc.sortingOrder}");
                }
            }
        }
    }

    private void ScanGraphics()
    {
        foreach (var g in _graphics)
        {
            if (g == null) continue;
            var cr = g.canvasRenderer;
            float eff = g.color.a;
            for (var tr = g.transform; tr != null; tr = tr.parent)
            {
                var cg = tr.GetComponent<CanvasGroup>();
                if (cg != null) eff *= cg.alpha;
            }
            string sig = $"en={g.enabled} act={g.gameObject.activeInHierarchy} a={R(g.color.a)} cr={(cr != null ? R(cr.GetAlpha()) : "-")} eff={R(eff)}";
            int id = g.GetInstanceID();
            if (!_sig.TryGetValue(id, out var old) || old != sig)
            {
                _sig[id] = sig;
                Log($"graphic {Path(g.transform)}: {sig}");
            }
        }
    }

    private void ScanCameras()
    {
        string sig = "";
        foreach (var c in Camera.allCameras)
        {
            if (c == null) continue;
            var bg = c.backgroundColor;
            sig += $"{c.gameObject.scene.name}/{c.gameObject.name} d={c.depth} clear={c.clearFlags} bg=({R(bg.r)},{R(bg.g)},{R(bg.b)},{R(bg.a)}) rt={(c.targetTexture != null)}; ";
        }
        if (sig != _camSig)
        {
            _camSig = sig;
            Log("cameras: " + sig);
        }
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    private static string R(float v) => (Mathf.Round(v * 10f) / 10f).ToString("F1");
}
