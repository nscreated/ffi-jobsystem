using System;
using UnityEngine;

namespace FFV.FF1Mod;

// Random battles that stopped for good. FFV's EncounterLot keeps a target (subtractSteps) that its step counter
// (moveCounter) has to reach, and draws a new one only after a battle, from the current map's step range; a map
// change keeps it, and the save stores both. Our maps without random battles have the range 30000-30000
// (FfiMapRows.Map, WorldMap.Steps), so a story battle in a town (Pravoka's pirates) left a target of 30000 behind:
// no battle for thousands of steps, on every later map. On a map that has random battles, such a target is
// replaced by one from that map's own range and the counter starts over. That also repairs a save made meanwhile.
internal static class FfiEncounters
{
    internal const int NoBattles = 30000;
    private static float _next;
    private static int _errors;

    internal static void Tick()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        try
        {
            var lot = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController?.encountLot;
            if (lot == null || lot.subtractSteps < NoBattles) return;
            int id = Last.Management.UserDataManager.Instance().CurrentMapId;
            var map = Last.Data.Master.MasterManager.Instance.GetData<Last.Data.Master.Map>(id);
            if (map == null || map.RequiredStepsMax <= 0 || map.RequiredStepsMax >= NoBattles) return;
            int was = lot.subtractSteps, moved = lot.moveCounter;
            lot.moveCounter = 0;
            lot.subtractSteps = UnityEngine.Random.Range(map.RequiredStepsMin, map.RequiredStepsMax + 1);
            Plugin.L.LogInfo($"[ENCOUNTERS] map {id}: target {was} (counter {moved}) left by a map without random battles -> {lot.subtractSteps} ({map.RequiredStepsMin}-{map.RequiredStepsMax})");
        }
        catch (Exception e) { if (_errors++ < 3) Plugin.L.LogError("[ENCOUNTERS] " + e); }
    }
}
