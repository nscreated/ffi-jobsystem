using System;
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
    public const string Guid = "com.typingcat.ffv.ff1mod";
    private const string OldGuid = "com.nscreated.ffv.ff1mod";   // until 2026-12-13 (GitHub user renamed)
    public const string Name = "FFV FF1 Mod";
    public const string Version = "0.2.3";

    internal static ManualLogSource L;

    // BepInEx names the config file after the plugin id: when the id changed, the player's settings were in the old
    // file. Copied once, before any setting is read (the new file doesn't exist until the first save); the old file
    // is left as it was.
    private void MigrateConfig()
    {
        try
        {
            string now = Config.ConfigFilePath;
            string old = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(now)!, OldGuid + ".cfg");
            if (System.IO.File.Exists(now) || !System.IO.File.Exists(old)) return;
            System.IO.File.Copy(old, now);
            Config.Reload();
            Log.LogInfo($"[CONFIG] settings carried over from {OldGuid}.cfg");
        }
        catch (Exception e) { Log.LogWarning("[CONFIG] could not carry the old settings over: " + e.Message); }
    }

    public override void Load()
    {
        L = Log;
        Log.LogInfo($"{Name} {Version} loaded");
        MigrateConfig();

        var logo = Config.Bind("Title", "TitleLogo", "Swap",
            new ConfigDescription(
                "Off = FFV's title logo. Swap = use the FFI logo from BepInEx/ff1-cache.",
                new AcceptableValueList<string>("Off", "Swap")));
        GameContext.Bind(Config);
        StartEquipment.Bind(Config);
        StartItems.Bind(Config);
        UnarmedFist.Bind(Config);
        FfiMusic.Bind(Config);
        Opening.Bind(Config);
        var startMap = Config.Bind("NewGame", "StartMap", "WorldMap",
            new ConfigDescription(
                "Off = stock opening. WorldMap = skip FFV's unskippable opening: new games start on the world map, on foot.",
                new AcceptableValueList<string>("Off", "WorldMap")));

        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
        SceneManager.sceneUnloaded += (UnityAction<Scene>)OnSceneUnloaded;

        StartModules(Config);
        FfiMusic.PatchVictory(new Harmony(Guid + ".victory"));
        GameSwitchMenu.Patch(new Harmony(Guid + ".gamemenu"));

        TitleLogo.On = logo.Value == "Swap";
        AddComponent<TitleLogo>();
        if (GameContext.Ffi && startMap.Value == "WorldMap") StartMap.Init();   // FFV: the stock opening
    }

    // the feature modules, each behind its own config switch
    private static void StartModules(ConfigFile cfg)
    {
        DemoWatch.Start(cfg);
        TitleFadeWhite.Start(cfg);
        NewCharacters.Bind(cfg);
        NewGameFlow.Start(cfg);
        FieldSprites.Start();
        JobSystem.Bind(cfg);
        FfiMagic.Bind(cfg);
        FfiItems.Bind(cfg);
        WorldMap.Start(cfg);
        FfiMaps.Start(cfg);
        Field.Patch();
        WalkSpeed.Start(cfg);
        if (FfiMaps.On) { FfiScripts.Patch(); FfiVehicles.Patch(); }
        OpeningGate.Patch();
        FfiMonsters.Start(cfg);
        AutoTest.Start(cfg);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        L.LogInfo($"[SCENE {Time.realtimeSinceStartup:F2}] loaded: {scene.name} ({mode})");
        TitleLogo.OnSceneLoaded(scene.name);
    }

    private static void OnSceneUnloaded(Scene scene) =>
        L.LogInfo($"[SCENE {Time.realtimeSinceStartup:F2}] unloaded: {scene.name}");
}
