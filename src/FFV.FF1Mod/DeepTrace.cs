using HarmonyLib;
using BepInEx.Configuration;

namespace FFV.FF1Mod;

internal static class DeepTrace
{
    // The method-hook tracer is retired. This entry point now starts the demo watcher.
    public static void Apply(Harmony h, ConfigFile cfg) => DemoWatch.Start(cfg);
}
