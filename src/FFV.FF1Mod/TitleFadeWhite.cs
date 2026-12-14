using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using Il2CppSystem.Fade;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// FFI fades between the CRIWARE splash (white background) and the title with WHITE:
// FadeOut(0, white) at the end of the splash, FadeIn(2, white) after the title window exists.
// FFV's startup makes the same two fades in BLACK (FadeOut(1, black) ... FadeIn(1, black)).
//  TitleFadeWhite   : recolours those black fades to white, for the boot only.
//  TitleFadeOutTime : replaces the duration of the first splash FadeOut (stock 1 s) - it runs over
//                     a blank white splash, so a shorter one is invisible. -1 = stock, 0 = FFI's.
// Window: opens when the Title scene first loads; closes at the first (float, Color) FadeIn
// after the TitleScreen scene has loaded.
internal static class TitleFadeWhite
{
    internal static ConfigEntry<string> Mode;
    internal static ConfigEntry<float> OutTime;
    private static bool _armed, _seenTitle, _titleScreenLoaded, _outDone;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Opening", "TitleFadeWhite", "On",
            new ConfigDescription(
                "On = the fades between the CRIWARE splash and the title are white (as in FFI) instead of black. Off = stock FFV.",
                new AcceptableValueList<string>("Off", "On")));
        OutTime = cfg.Bind("Opening", "TitleFadeOutTime", 0f,
            new ConfigDescription(
                "Duration in seconds of the first splash fade-out (it runs over the blank white splash). -1 = stock (1 s). 0 = instant, as FFI does. Needs TitleFadeWhite=On.",
                new AcceptableValueRange<float>(-1f, 1f)));
        if (Mode.Value != "On" || !GameContext.Ffi) return;
        try
        {
            SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnLoaded;
            var h = new Harmony(Plugin.Guid + ".fadewhite");
            int n = 0;
            foreach (var m in typeof(FadeManager).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (m.Name != "FadeIn" && m.Name != "FadeOut") continue;
                var ps = m.GetParameters();
                if (ps.Length != 2 || ps[1].ParameterType != typeof(Color)) continue;
                h.Patch(m, prefix: new HarmonyMethod(typeof(TitleFadeWhite), nameof(Prefix)));
                n++;
            }
            Plugin.L.LogInfo($"[TFW] on, out-time {OutTime.Value:F2}, hooked {n} FadeManager (float, Color) methods");
        }
        catch (Exception e) { Plugin.L.LogError("[TFW] setup failed: " + e); }
    }

    private static void OnLoaded(Scene s, LoadSceneMode mode)
    {
        if (s.name == "Title" && !_seenTitle) { _seenTitle = true; _armed = true; }
        else if (s.name == "TitleScreen" && _armed) _titleScreenLoaded = true;
    }

    internal static void Prefix(MethodBase __originalMethod, ref Color color, ref float duration)
    {
        try
        {
            if (!_armed) return;
            string name = __originalMethod.Name;

            if (name == "FadeOut" && !_outDone && duration > 0f && OutTime.Value >= 0f)
            {
                _outDone = true;
                Plugin.L.LogInfo($"[TFW {Time.realtimeSinceStartup:F2}] f{Time.frameCount} FadeOut duration {duration:F2} -> {OutTime.Value:F2}");
                duration = OutTime.Value;
            }

            if (color.r < 0.02f && color.g < 0.02f && color.b < 0.02f)
            {
                color = new Color(1f, 1f, 1f, color.a);
                Plugin.L.LogInfo($"[TFW {Time.realtimeSinceStartup:F2}] f{Time.frameCount} {name}: black -> white");
            }
            if (_titleScreenLoaded && name == "FadeIn")
            {
                _armed = false;
                Plugin.L.LogInfo($"[TFW {Time.realtimeSinceStartup:F2}] f{Time.frameCount} window closed");
            }
        }
        catch { }
    }
}
