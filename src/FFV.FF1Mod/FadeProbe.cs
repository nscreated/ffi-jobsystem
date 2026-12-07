using System;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppSystem.Fade;
using UnityEngine;

namespace FFV.FF1Mod;

// Recon, log-only. Finds the global FadeManager and logs its state whenever it changes
// (alpha rounded to 0.1), for the first 40 s after launch, and logs the arguments of
// FadeIn/FadeOut/FadeOutAsync/ColorFade calls (first 30). Changes nothing.
public class FadeProbe : MonoBehaviour
{
    public FadeProbe(IntPtr ptr) : base(ptr) { }

    internal static ConfigEntry<string> Mode;

    private FadeManager _fm;
    private float _nextFind;
    private string _last = "";
    private bool _errLogged;
    private bool _notFoundLogged;
    private static int _calls;
    internal static float EndAt = 40f;
    internal static int MaxCalls = 30;
    internal static bool Snapshots = true;
    private static readonly float[] CamTimes = { 15.0f, 16.5f, 17.5f, 20.0f };
    private int _camIdx;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "FadeProbe", "Off",
            new ConfigDescription(
                "Log = log the global FadeManager's state changes and FadeIn/FadeOut calls for the first 40 s. Read-only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (Mode.Value == "Off") return;
        try { IL2CPPChainloader.AddUnityComponent<FadeProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[FADE] could not start probe: " + e); }

        try
        {
            var h = new Harmony(Plugin.Guid + ".fade");
            int n = 0;
            foreach (var m in typeof(FadeManager).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (m.Name != "FadeIn" && m.Name != "FadeOut" && m.Name != "FadeOutAsync" && m.Name != "ColorFade")
                    continue;
                h.Patch(m, prefix: new HarmonyMethod(typeof(FadeProbe), nameof(CallPrefix)));
                n++;
            }
            Plugin.L.LogInfo($"[FADE] hooked {n} FadeManager methods (log-only)");
        }
        catch (Exception e) { Plugin.L.LogError("[FADE] hook failed: " + e); }
    }

    internal static void CallPrefix(MethodBase __originalMethod, object[] __args)
    {
        try
        {
            if (++_calls > MaxCalls) return;
            string a = "";
            if (__args != null)
            {
                for (int i = 0; i < __args.Length; i++)
                {
                    string s;
                    try { s = __args[i]?.ToString() ?? "null"; } catch { s = "?"; }
                    a += (i > 0 ? ", " : "") + s;
                }
            }
            Plugin.L.LogInfo($"[FADE {Time.realtimeSinceStartup:F2}] f{Time.frameCount} CALL {__originalMethod.Name}({a})");
        }
        catch { }
    }

    public void Update()
    {
        try
        {
            float t = Time.realtimeSinceStartup;
            if (t > EndAt) return;

            if (Snapshots && _camIdx < CamTimes.Length && t >= CamTimes[_camIdx])
            {
                LogCameras(CamTimes[_camIdx]);
                _camIdx++;
            }

            if (_fm == null)
            {
                if (t < _nextFind) return;
                _nextFind = t + 0.25f;
                _fm = UnityEngine.Object.FindObjectOfType<FadeManager>();
                if (_fm == null)
                {
                    if (t > 30f && !_notFoundLogged)
                    {
                        _notFoundLogged = true;
                        Plugin.L.LogWarning("[FADE] FadeManager not found after 30 s");
                    }
                    return;
                }
                _last = "";
                Plugin.L.LogInfo($"[FADE {t:F2}] FadeManager found, frame {Time.frameCount}");
            }

            var img = _fm.fadeImage;
            string imgPart = "img=null";
            if (img != null)
            {
                var c = img.color;
                imgPart = $"img en={img.enabled} act={img.gameObject.activeInHierarchy} col=({R(c.r)},{R(c.g)},{R(c.b)}) a={R(c.a)}";
            }
            string crPart = "cr=null";
            var cr = _fm.canvasRenderer;
            if (cr != null) crPart = $"cr a={R(cr.GetAlpha())}";
            var tc = _fm.targetColor;
            string line = $"{imgPart} {crPart} target=({R(tc.r)},{R(tc.g)},{R(tc.b)},{R(tc.a)}) out={_fm.IsStateFadeOut()} in={_fm.IsStateFadeIn()} fin={_fm.IsFadeFinish()} inDone={_fm.isFadeInComplete}";
            if (line != _last)
            {
                _last = line;
                Plugin.L.LogInfo($"[FADE {t:F2}] f{Time.frameCount} {line}");
            }
        }
        catch (Exception e)
        {
            if (!_errLogged) { _errLogged = true; Plugin.L.LogError("[FADE] update failed: " + e); }
        }
    }

    private static void LogCameras(float tag)
    {
        try
        {
            var cams = Resources.FindObjectsOfTypeAll<Camera>();
            Plugin.L.LogInfo($"[CAM {Time.realtimeSinceStartup:F2}] snapshot @{tag:F1}");
            foreach (var c in cams)
            {
                if (c == null || !c.gameObject.scene.IsValid()) continue;
                var bg = c.backgroundColor;
                Plugin.L.LogInfo($"[CAM] {c.gameObject.name} scene={c.gameObject.scene.name} en={c.enabled} act={c.gameObject.activeInHierarchy} depth={c.depth} clear={c.clearFlags} bg=({R(bg.r)},{R(bg.g)},{R(bg.b)},{R(bg.a)}) mask={c.cullingMask} rt={(c.targetTexture != null)}");
            }
        }
        catch (Exception e) { Plugin.L.LogError("[CAM] snapshot failed: " + e.Message); }
    }

    private static string R(float v) => (Mathf.Round(v * 10f) / 10f).ToString("F1");
}
