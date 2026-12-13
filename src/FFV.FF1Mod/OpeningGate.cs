using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Last.Map;

namespace FFV.FF1Mod;

// FFV runs a map's sc_e_0001 as its entry event every time the party arrives (EventActionScript.RunScript("")),
// not only on a new game (seen with [Recon] Scripts = Log: leaving a town re-ran it). Map 1001's sc_e_0001 is
// FFI's opening (Opening), and FFI's script has no flag guard of its own (FFI starts it from its new-game code).
// So the new game's first entry event (after the title's New Game, FFV's InitNewGame) may run, and map 1001's
// entry event never otherwise:
// any other arrival on map 1001 (leaving a town, loading a save) gets "no entry event", as on an FFV map
// without sc_e_0001.
internal static class OpeningGate
{
    private static bool _pending;

    internal static void Patch()
    {
        if (!Opening.On) return;
        try
        {
            var h = new Harmony(Plugin.Guid + ".openinggate");
            var inits = typeof(EventActionScript).Assembly.GetTypes()
                .Select(t => t.GetMethod("InitNewGame", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Where(m => m != null && m.GetParameters().Length == 0).ToList();
            foreach (var m in inits) h.Patch(m, postfix: new HarmonyMethod(typeof(OpeningGate), nameof(NewGame)));
            var run = AccessTools.Method(typeof(EventActionScript), nameof(EventActionScript.RunScript), new[] { typeof(string), typeof(bool), typeof(bool) });
            h.Patch(run, prefix: new HarmonyMethod(typeof(OpeningGate), nameof(RunPre)), postfix: new HarmonyMethod(typeof(OpeningGate), nameof(RunPost)));
            Plugin.L.LogInfo($"[OPENING] gate: new game hooks {string.Join(", ", inits.Select(m => m.DeclaringType!.Name))}");
        }
        catch (Exception e) { Plugin.L.LogError("[OPENING] gate patch failed: " + e); }
    }

    private static void NewGame()
    {
        _pending = true;
        Plugin.L.LogInfo("[OPENING] new game: the opening may play once");
    }

    private static int Map() { try { return Last.Management.UserDataManager.Instance()?.CurrentMapId ?? -1; } catch { return -1; } }

    private static bool OnWorld()
    {
        try { return Last.Management.UserDataManager.Instance()?.CurrentMapId == WorldMap.MapId; } catch { return false; }
    }

    private static bool RunPre(string scriptName, ref bool __result)
    {
        if (AutoTest.On) Plugin.L.LogInfo($"[MAPS] test: run script \"{scriptName}\" on map {Map()}");
        // a test that starts on a chosen world-map point (STARTPOINT) skips the opening, which would end at Corneria
        if (string.IsNullOrEmpty(scriptName) && _pending && OnWorld() && AutoTest.StartMap == WorldMap.MapId && AutoTest.StartPoint > 0)
        {
            _pending = false;
            Plugin.L.LogInfo("[OPENING] test start on a world-map point: no opening");
            __result = false;
            return false;
        }
        if (!string.IsNullOrEmpty(scriptName) || !OnWorld() || _pending) return true;
        __result = false;           // no entry event
        return false;
    }

    private static void RunPost(string scriptName, bool __result)
    {
        // the new game's first entry event, wherever the game starts (a test start map is not the world map)
        if (string.IsNullOrEmpty(scriptName) && _pending)
        {
            _pending = false;
            Plugin.L.LogInfo($"[OPENING] gate: new game's entry event on map {Map()} (ran: {__result}); later arrivals on map 1001 skip the opening");
        }
    }
}
