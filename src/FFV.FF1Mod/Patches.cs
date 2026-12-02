using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Last.FF5.Demo;

namespace FFV.FF1Mod;

internal static class AdStub
{
    private static readonly Dictionary<string, int> Counts = new();

    private static string Mode
    {
        get
        {
            try { return Plugin.Mode?.Value ?? "Off"; }
            catch { return "Off"; }
        }
    }

    private static void Note(string name, string verdict)
    {
        try
        {
            Counts.TryGetValue(name, out var n);
            Counts[name] = ++n;
            if (n <= 3)
                Plugin.L?.LogInfo($"[AD {UnityEngine.Time.realtimeSinceStartup:F2}] {name} #{n} -> {verdict}");
        }
        catch { }
    }

    public static void Apply(Harmony h)
    {
        foreach (var name in new[] { "Load", "Setup", "StopRestartTimer", "Unload", "Destroy" })
            Hook(h, name, nameof(VoidPrefix));
        Hook(h, "IsLoaded", nameof(IsLoadedPrefix));
    }

    private static void Hook(Harmony h, string method, string prefix)
    {
        try
        {
            var orig = AccessTools.Method(typeof(AdvertisementDemoAccessor), method);
            if (orig == null)
            {
                Plugin.L.LogWarning($"[AD] not found: AdvertisementDemoAccessor.{method}");
                return;
            }
            h.Patch(orig, prefix: new HarmonyMethod(typeof(AdStub), prefix));
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[AD] patch failed for {method}: {e.Message}");
        }
    }

    internal static bool VoidPrefix(MethodBase __originalMethod)
    {
        var mode = Mode;
        var name = __originalMethod.Name;
        if (mode == "Stub") { Note(name, "skipped"); return false; }
        if (mode == "TraceOnly") Note(name, "original");
        return true;
    }

    internal static bool IsLoadedPrefix(ref bool __result)
    {
        var mode = Mode;
        if (mode == "Stub") { __result = true; Note("IsLoaded", "forced true"); return false; }
        if (mode == "TraceOnly") Note("IsLoaded", "original");
        return true;
    }
}
