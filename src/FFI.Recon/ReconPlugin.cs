using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

// Same namespace and a "Plugin" shim so the linked FFV probes (FadeProbe, SplashProbe) compile unchanged.
namespace FFV.FF1Mod;

internal static class Plugin
{
    public const string Guid = "com.nscreated.ffi.recon";
    internal static ManualLogSource L;
}

// Recon for the real FINAL FANTASY PR. Log-only: scene events, a few one-shot method calls,
// FadeManager calls/state (FadeProbe), Splash/title graphics (SplashProbe), enabled cameras,
// and the new-game party window (NewGameRecon).
[BepInPlugin(Plugin.Guid, "FFI Recon", "0.2.0")]
public class ReconPlugin : BasePlugin
{
    public override void Load()
    {
        Plugin.L = Log;
        Log.LogInfo("FFI Recon loaded");

        // Pre-bind with default Log so the shared probes (default Off in FFV) are on here.
        Config.Bind("Recon", "FadeProbe", "Log", "Log = log FadeManager state and calls.");
        Config.Bind("Recon", "SplashProbe", "Log", "Log = log Splash/title graphics and cameras around the splash.");

        // Run the fader probe for the whole session (15 min), with a bigger call log and no camera dumps.
        FadeProbe.EndAt = 900f;
        FadeProbe.MaxCalls = 300;
        FadeProbe.Snapshots = false;

        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnLoaded;
        SceneManager.sceneUnloaded += (UnityAction<Scene>)OnUnloaded;

        var h = new Harmony(Plugin.Guid + ".trace");
        Hook(h, typeof(Last.UI.SplashController), "Initialize");
        Hook(h, typeof(Last.UI.SplashController), "CreateState");
        Hook(h, typeof(Last.UI.SplashController), "Destroy");
        Hook(h, typeof(Last.Scene.SceneTitle), "CreateInstance");
        Hook(h, typeof(Last.Scene.SceneTitle), "DestroyInstance");
        Hook(h, typeof(Last.Scene.SceneTitleScreen), "CreateInstance");
        Hook(h, typeof(Last.Scene.SceneTitleScreen), "CreateTitleWindow");

        FadeProbe.Start(Config);
        SplashProbe.Start(Config);
        AddComponent<CamLog>();
        AddComponent<NewGameRecon>();
    }

    private static void OnLoaded(Scene s, LoadSceneMode m) =>
        Plugin.L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] f{Time.frameCount} sceneLoaded: {s.name} ({m})");

    private static void OnUnloaded(Scene s) =>
        Plugin.L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] f{Time.frameCount} sceneUnloaded: {s.name}");

    private static void Hook(Harmony h, Type t, string name)
    {
        try
        {
            var m = AccessTools.Method(t, name);
            if (m == null) { Plugin.L.LogWarning($"[TRACE] not found: {t.Name}.{name}"); return; }
            h.Patch(m, prefix: new HarmonyMethod(typeof(ReconPlugin), nameof(Pre)));
        }
        catch (Exception e) { Plugin.L.LogWarning($"[TRACE] hook failed {t.Name}.{name}: {e.Message}"); }
    }

    internal static void Pre(MethodBase __originalMethod) =>
        Plugin.L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] f{Time.frameCount} {__originalMethod.DeclaringType.FullName}.{__originalMethod.Name}");
}

// Logs the set of enabled cameras whenever it changes, for the first 15 minutes.
public class CamLog : MonoBehaviour
{
    public CamLog(IntPtr ptr) : base(ptr) { }

    private string _sig = "";
    private float _next;

    public void Update()
    {
        float t = Time.realtimeSinceStartup;
        if (t > 900f || t < _next) return;
        _next = t + 0.1f;
        string sig = "";
        foreach (var c in Camera.allCameras)
        {
            if (c == null) continue;
            var bg = c.backgroundColor;
            sig += $"{c.gameObject.scene.name}/{c.gameObject.name} d={c.depth} clear={c.clearFlags} bg=({bg.r:F1},{bg.g:F1},{bg.b:F1},{bg.a:F1}) rt={(c.targetTexture != null)}; ";
        }
        if (sig != _sig)
        {
            _sig = sig;
            Plugin.L.LogInfo($"[CAMS {t:F2}] f{Time.frameCount} {sig}");
        }
    }
}
