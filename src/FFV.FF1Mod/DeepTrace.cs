using HarmonyLib;
using BepInEx.Configuration;

namespace FFV.FF1Mod;

internal static class DeepTrace
{
    // The method-hook tracer is retired. This entry point starts the demo watcher,
    // the (log-only) fade and splash probes, the title fade colour fix, the input probe and NewGameFlow.
    public static void Apply(Harmony h, ConfigFile cfg)
    {
        DemoWatch.Start(cfg);
        FadeProbe.Start(cfg);
        SplashProbe.Start(cfg);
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
        WorldMap.Start(cfg);
        FfiMonsters.Start(cfg);
        AutoTest.Start(cfg);
    }
}
