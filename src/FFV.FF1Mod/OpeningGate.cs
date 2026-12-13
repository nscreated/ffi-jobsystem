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
            // ChangeMap's follow-up script (FFI's bridge: ChangeMap to the world with sc_e_0005_1) is reserved here and
            // run by the arrival's RunScript(""): that arrival is not the opening
            var reserve = typeof(EventActionScript).Assembly.GetTypes()
                .Select(t => t.GetMethod("ReserveNextScript", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .FirstOrDefault(m => m != null);
            if (reserve != null)
            {
                _next = reserve.DeclaringType!.GetMethod("GetNextScript", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                h.Patch(reserve, postfix: new HarmonyMethod(typeof(OpeningGate), nameof(Reserved)));
            }
            else Plugin.L.LogWarning("[OPENING] gate: ReserveNextScript not found; a ChangeMap's script on the world map would be skipped");
            var run = AccessTools.Method(typeof(EventActionScript), nameof(EventActionScript.RunScript), new[] { typeof(string), typeof(bool), typeof(bool) });
            h.Patch(run, prefix: new HarmonyMethod(typeof(OpeningGate), nameof(RunPre)), postfix: new HarmonyMethod(typeof(OpeningGate), nameof(RunPost)));
            Plugin.L.LogInfo($"[OPENING] gate: new game hooks {string.Join(", ", inits.Select(m => m.DeclaringType!.Name))}");
        }
        catch (Exception e) { Plugin.L.LogError("[OPENING] gate patch failed: " + e); }
    }

    private static MethodInfo? _next;
    private static string? _reserved;   // the script a ChangeMap reserved for the next arrival
    internal static bool ReservedPending => _reserved != null;

    private static void Reserved(object[] __args)
    {
        string name = "?";
        try { if (_next != null) name = _next.Invoke(null, __args) as string ?? "?"; } catch { }
        if (string.IsNullOrEmpty(name)) return;
        _reserved = name;
        Plugin.L.LogInfo($"[OPENING] gate: next arrival runs the reserved script {name}");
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
        if (AutoTest.On) Plugin.L.LogInfo($"[SCRIPTS] the game starts script \"{scriptName}\" on map {Map()} (any cause: a walk, a talk, RunScript)");
        // a test that starts on a chosen world-map point (STARTPOINT) skips the opening, which would end at Corneria
        if (string.IsNullOrEmpty(scriptName) && _pending && OnWorld() && AutoTest.StartMap == WorldMap.MapId && AutoTest.StartPoint > 0)
        {
            _pending = false;
            Plugin.L.LogInfo("[OPENING] test start on a world-map point: no opening");
            __result = false;
            return false;
        }
        if (!string.IsNullOrEmpty(scriptName) || !OnWorld() || _pending) return true;
        if (_reserved != null) { _reserved = null; return true; }   // a ChangeMap's script, not the opening
        __result = false;           // no entry event
        return false;
    }

    private static void RunPost(string scriptName, bool __result)
    {
        if (string.IsNullOrEmpty(scriptName) && !OnWorld()) _reserved = null;   // used by an arrival elsewhere
        // the new game's first entry event, wherever the game starts (a test start map is not the world map)
        if (string.IsNullOrEmpty(scriptName) && _pending)
        {
            _pending = false;
            Plugin.L.LogInfo($"[OPENING] gate: new game's entry event on map {Map()} (ran: {__result}); later arrivals on map 1001 skip the opening");
        }
    }
}
