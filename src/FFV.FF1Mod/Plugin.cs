using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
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
    internal static ConfigEntry<string> Mode;
    internal static ConfigEntry<bool> DumpScenes;
    internal static ConfigEntry<string> LogoMode;
    internal static ConfigEntry<string> LogoFast;
    internal static ConfigEntry<string> DumpPartyMode;
    internal static ConfigEntry<string> NewGameTraceMode;
    internal static ConfigEntry<string> NewGameWatchMode;
    internal static ConfigEntry<string> CharSelectMode;
    internal static ConfigEntry<string> Ff1GameDir;
    internal static ConfigEntry<string> HoldMode;
    internal static ConfigEntry<string> PartyTestMode;
    internal static ConfigEntry<string> StartMapTestMode;
    internal static ConfigEntry<string> StartMapMode;

    public override void Load()
    {
        L = Log;
        Log.LogInfo($"{Name} {Version} loaded");

        Mode = Config.Bind("Opening", "AdvertisementMode", "Stub",
            new ConfigDescription(
                "Off = stock FFV intro. TraceOnly = stock plus logging. Stub = no demo animation (FFI-style).",
                new AcceptableValueList<string>("Off", "TraceOnly", "Stub")));
        DumpScenes = Config.Bind("Debug", "DumpScenes", false,
            "Write scene hierarchy dumps to BepInEx/dumps.");
        LogoMode = Config.Bind("Title", "TitleLogo", "Log",
            new ConfigDescription(
                "Off = nothing. Log = log the title logo layout only. Swap = use the FFI logo from BepInEx/ff1-cache.",
                new AcceptableValueList<string>("Off", "Log", "Swap")));
        LogoFast = Config.Bind("Title", "TitleLogoFast", "On",
            new ConfigDescription(
                "Off = swap on a 0.5 s poll (m1-logo behaviour). On = when the title scene loads, preload the logo and poll every frame (LateUpdate) for up to 10 s so the stock FFV logo is not drawn. Only used with TitleLogo=Swap.",
                new AcceptableValueList<string>("Off", "On")));
        DumpPartyMode = Config.Bind("Recon", "DumpParty", "Off",
            new ConfigDescription(
                "Log = read-only dump of owned characters/party/corps when they change.",
                new AcceptableValueList<string>("Off", "Log")));
        NewGameTraceMode = Config.Bind("Recon", "NewGameTrace", "Off",
            new ConfigDescription(
                "Log = log-only hooks on the new-game creation methods. DANGEROUS: hooks fire thousands of times a second.",
                new AcceptableValueList<string>("Off", "Log")));
        NewGameWatchMode = Config.Bind("Recon", "NewGameWatch", "Off",
            new ConfigDescription(
                "Log = poll the new-game window controller (expensive scan).",
                new AcceptableValueList<string>("Off", "Log")));
        GameContext.Bind(Config);
        StartEquipment.Bind(Config);
        StartItems.Bind(Config);
        UnarmedFist.Bind(Config);
        FfiMusic.Bind(Config);
        Opening.Bind(Config);
        CharSelectMode = Config.Bind("NewGame", "CharacterSelect", "Off",
            new ConfigDescription(
                "Off = nothing. Log = on BepInEx/ff1-cache/probe.now, load FFI's new-game bundles from the FFI install, log their contents, unload.",
                new AcceptableValueList<string>("Off", "Log")));
        Ff1GameDir = Config.Bind("NewGame", "FF1GameDir", "",
            "Full path of the FINAL FANTASY PR folder. Empty = the folder next to the FFV install.");
        HoldMode = Config.Bind("NewGame", "Hold", "Off",
            new ConfigDescription(
                "Off = nothing. Log = log the stock new-game controller's state. Test = also freeze the game clock for 3s when it reaches Select.",
                new AcceptableValueList<string>("Off", "Log", "Test")));
        PartyTestMode = Config.Bind("NewGame", "PartyTest", "Off",
            new ConfigDescription(
                "Off = nothing. Try = once, when the stock flow reaches Select, call CreateSpecifyPlayerCharacters(1,2,3,4,5) and log owned counts. Experimental: do not save afterwards.",
                new AcceptableValueList<string>("Off", "Try")));
        StartMapTestMode = Config.Bind("NewGame", "StartMapTest", "Off",
            new ConfigDescription(
                "Recon, superseded by StartMap. Off = nothing. Log = log the start rows at Select and on every scene load. Try = also write map 1 / point 1000 at TitleScreen load.",
                new AcceptableValueList<string>("Off", "Log", "Try")));
        StartMapMode = Config.Bind("NewGame", "StartMap", "Off",
            new ConfigDescription(
                "Off = stock opening. Log = log the player position after the field loads, change nothing. WorldMap = skip the unskippable opening: new games start on the world map (Map_10010), on foot. Do not save while testing.",
                new AcceptableValueList<string>("Off", "Log", "WorldMap")));

        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
        SceneManager.sceneUnloaded += (UnityAction<Scene>)OnSceneUnloaded;

        Harmony.CreateAndPatchAll(typeof(Trace), Guid);
        AdStub.Apply(new Harmony(Guid + ".adstub"));
        DeepTrace.Apply(new Harmony(Guid + ".deep"), Config);
        FfiMusic.PatchVictory(new Harmony(Guid + ".victory"));

        TitleLogo.Mode = LogoMode.Value;
        TitleLogo.Fast = LogoFast.Value == "On";
        AddComponent<TitleLogo>();

        PartyDump.Mode = DumpPartyMode.Value;
        if (PartyDump.Mode != "Off") AddComponent<PartyDump>();

        NewGameWatch.Mode = NewGameWatchMode.Value;
        if (NewGameWatch.Mode != "Off") AddComponent<NewGameWatch>();

        NewGameTrace.Apply(new Harmony(Guid + ".newgame"), NewGameTraceMode.Value);

        CharacterSelect.Mode = CharSelectMode.Value;
        CharacterSelect.Ff1Dir = Ff1GameDir.Value;
        if (CharacterSelect.Mode != "Off") AddComponent<CharacterSelect>();

        PartyTest.Mode = PartyTestMode.Value;
        NewGameHold.OnSelectReached = PartyTest.OnSelect;
        NewGameHold.Mode = HoldMode.Value;

        StartMapTest.Mode = StartMapTestMode.Value;
        if (StartMapTest.Mode != "Off")
        {
            NewGameHold.OnSelectReached += StartMapTest.OnSelect;
            StartMapTest.Init();
        }

        StartMap.Mode = StartMapMode.Value;
        if (StartMap.Mode != "Off")
        {
            StartMap.Init();
            AddComponent<StartMapWatch>();
        }

        if ((PartyTest.Mode != "Off" || StartMapTest.Mode != "Off") && NewGameHold.Mode == "Off") NewGameHold.Mode = "Log";
        if (NewGameHold.Mode != "Off") AddComponent<NewGameHold>();

        if (DumpScenes.Value) AddComponent<Runner>();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        L.LogInfo($"[TRACE {Time.realtimeSinceStartup:F2}] sceneLoaded: {scene.name} ({mode})");
        TitleLogo.OnSceneLoaded(scene.name);
        if (DumpScenes.Value) Dumper.DumpScene(scene, "load");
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
            M(typeof(Last.UI.SplashController), "PlaySplash"),
            M(typeof(Last.FF5.Demo.AdvertisementInitializer), "Initialize"),
            M(typeof(Last.Management.GameStateUpdater), "SwitchStateAfterAdvertisementTransition"),
            M(typeof(Last.Scene.SceneTitle), "CreateInstance"),
            M(typeof(Last.Scene.SceneTitle), "InitCompleted"),
            M(typeof(Last.Scene.SceneTitleScreen), "CreateInstance"),
            M(typeof(Last.Scene.SceneTitleScreen), "CreateTitleWindow"),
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
