using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "com.nscreated.ffv.ff1mod";
    public const string Name = "FFV FF1 Mod";
    public const string Version = "0.1.0";

    internal static ManualLogSource L;

    public override void Load()
    {
        L = Log;
        Log.LogInfo($"{Name} {Version} loaded");

        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
        SceneManager.sceneUnloaded += (UnityAction<Scene>)OnSceneUnloaded;

        Harmony.CreateAndPatchAll(typeof(Trace), Guid);
        AddComponent<Runner>();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] sceneLoaded: {scene.name} ({mode})");
        Dumper.DumpScene(scene, "load");
    }

    private static void OnSceneUnloaded(Scene scene) =>
        L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] sceneUnloaded: {scene.name}");
}

[HarmonyPatch]
internal static class Trace
{
    private static MethodBase M(Type t, string name)
    {
        try
        {
            var m = AccessTools.Method(t, name);
            if (m == null) Plugin.L.LogWarning($"[TRACE] not found: {t.Name}.{name}");
            return m;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[TRACE] lookup failed: {t.Name}.{name}: {e.Message}");
            return null;
        }
    }

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets()
    {
        var list = new List<MethodBase>
        {
            M(typeof(SceneBoot), "Start"),
            M(typeof(SceneBoot), "CreateInstance"),
            M(typeof(SceneBoot), "Load"),
            M(typeof(SceneBoot), "RequestLoadScene"),
            M(typeof(SceneBoot), "LoadSceneWait"),
            M(typeof(SceneSplash), "Load"),
            M(typeof(SceneSplash), "CreateSplashScreen"),
            M(typeof(SceneSplash), "ChangeToTheTitleSceneWithBlackFade"),
            M(typeof(SceneSplash), "ChangeToTheTitleSceneWithWhiteFade"),
            M(typeof(SceneSplash), "GotoTitle"),
            M(typeof(Last.UI.SplashController), "PlaySplash"),
            M(typeof(Last.FF5.Demo.AdvertisementInitializer), "Initialize"),
            M(typeof(Last.Management.GameStateUpdater), "SwitchStateAfterAdvertisementTransition"),
            M(typeof(Last.Scene.SceneTitle), "CreateInstance"),
            M(typeof(Last.Scene.SceneTitle), "InitCompleted"),
        };
        list.RemoveAll(m => m == null);
        return list;
    }

    [HarmonyPrefix]
    private static void Pre(MethodBase __originalMethod)
    {
        Plugin.L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] {__originalMethod.DeclaringType.FullName}.{__originalMethod.Name}");
    }
}
