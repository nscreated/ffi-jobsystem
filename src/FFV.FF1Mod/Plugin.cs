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
    public const string Version = "0.2.1";

    internal static ManualLogSource L;
    internal static ConfigEntry<string> LogoMode;
    internal static ConfigEntry<string> LogoFast;
    internal static ConfigEntry<string> DumpPartyMode;
    internal static ConfigEntry<string> NewGameTraceMode;
    internal static ConfigEntry<string> NewGameWatchMode;
    internal static ConfigEntry<string> CharSelectMode;
    internal static ConfigEntry<string> Ff1GameDir;
    internal static ConfigEntry<string> HoldMode;
    internal static ConfigEntry<string> PartyTestMode;
    internal static ConfigEntry<string> StartMapMode;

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

        LogoMode = Config.Bind("Title", "TitleLogo", "Swap",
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
        StartMapMode = Config.Bind("NewGame", "StartMap", "WorldMap",
            new ConfigDescription(
                "Off = stock opening. Log = log the player position after the field loads, change nothing. WorldMap = skip the unskippable opening: new games start on the world map (Map_10010), on foot.",
                new AcceptableValueList<string>("Off", "Log", "WorldMap")));

        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
        SceneManager.sceneUnloaded += (UnityAction<Scene>)OnSceneUnloaded;

        StartModules(Config);
        FfiMusic.PatchVictory(new Harmony(Guid + ".victory"));
        GameSwitchMenu.Patch(new Harmony(Guid + ".gamemenu"));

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

        StartMap.Mode = GameContext.Ffi ? StartMapMode.Value : "Off";   // FFV: the stock opening
        if (StartMap.Mode != "Off")
        {
            StartMap.Init();
            AddComponent<StartMapWatch>();
        }

        if (PartyTest.Mode != "Off" && NewGameHold.Mode == "Off") NewGameHold.Mode = "Log";
        if (NewGameHold.Mode != "Off") AddComponent<NewGameHold>();
    }

    // the feature modules and recon probes, each behind its own config switch
    private static void StartModules(ConfigFile cfg)
    {
        DemoWatch.Start(cfg);
        TitleFadeWhite.Start(cfg);
        InputProbe.Start(cfg);
        NewCharsProbe.Start(cfg);
        FieldCharsProbe.Start(cfg);
        WorldMapProbe.Start(cfg);
        MonsterProbe.Start(cfg);
        WeaponProbe.Start(cfg);
        ScriptProbe.Start(cfg);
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
