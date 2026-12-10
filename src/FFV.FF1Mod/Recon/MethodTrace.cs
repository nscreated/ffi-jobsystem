using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace FFV.FF1Mod;

// Recon helper: logs the first calls of the named methods of a type, as "[TRACE t] Type.Method #n". Prefixes only, they never change behaviour. Used by WorldMapProbe
// to compare a working map entry with a stuck one.
internal static class MethodTrace
{
    private static readonly Dictionary<string, int> Counts = new();
    private const int PerMethod = 3;
    private static readonly HashSet<string> Skip = new() { "Update", "LateUpdate", "FixedUpdate", "OnGUI", "Finalize", "GetHashCode", "Equals", "ToString" };

    // Patching every method of a large type breaks the game (interop trampoline errors, freeze): name them.
    internal static void Patch(Harmony h, Type t, params string[] names)
    {
        int n = 0;
        var want = new HashSet<string>(names);
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            if (!want.Contains(m.Name) || m.IsGenericMethod || m.IsAbstract) continue;
            try { h.Patch(m, prefix: new HarmonyMethod(typeof(MethodTrace), nameof(Prefix))); n++; }
            catch (Exception e) { Plugin.L.LogWarning($"[TRACE] {t.Name}.{m.Name}: {e.Message}"); }
        }
        Plugin.L.LogInfo($"[TRACE] {t.Name}: {n} methods");
    }

    private static void Prefix(MethodBase __originalMethod)
    {
        try
        {
            string key = __originalMethod.DeclaringType?.Name + "." + __originalMethod.Name;
            Counts.TryGetValue(key, out var c);
            Counts[key] = ++c;
            if (c <= PerMethod) Plugin.L.LogInfo($"[TRACE {UnityEngine.Time.realtimeSinceStartup:F2}] {key} #{c}");
        }
        catch { }
    }
}
