using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// [NewGame] StartMap = WorldMap: when the TitleScreen scene loads (initialize_data is readable and the new-game click
// is still far away), write INT_START_MAP_ID.Value1 (the map) and INT_MAP_POINTIN.Value1 (its entry point), so the
// stock flow skips FFV's unskippable opening and starts there on foot. Value2 of both rows is never touched.
// No Harmony hooks. Setters are protected in the interop, so they are called by reflection.
internal static class StartMap
{
    private const string MapKey = "INT_START_MAP_ID";
    private const string PointKey = "INT_MAP_POINTIN";
    // FFI world: its own map 1001; AutoTest can override (e.g. FFV's map 1 with the FFI map active)
    private static int TargetMap => AutoTest.StartMap > 0 ? AutoTest.StartMap : WorldMap.On ? WorldMap.MapId : 1;
    private static int TargetPoint => AutoTest.StartPoint > 0 ? AutoTest.StartPoint : TargetMap == WorldMap.MapId ? WorldMap.StartPoint : 1000;   // FFI world: outside Corneria

    private static bool _written;
    private static bool _fieldLoaded;

    internal static void Init()
    {
        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        try
        {
            if (scene.name == "TitleScreen" && !_written) Write();
            if (scene.name != "FieldMap" || _fieldLoaded) return;
            _fieldLoaded = true;
            if (AutoTest.On) FfiFlags.TestSet(AutoTest.Flags?.Value ?? "");   // test FLAGS before the start map's entry script runs
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[STARTMAP] scene handler failed: {e.Message}");
        }
    }

    private static void Write()
    {
        var mapRow = FindRow(MapKey);
        var pointRow = FindRow(PointKey);
        if (mapRow == null || pointRow == null)
        {
            Plugin.L.LogWarning($"[STARTMAP] rows not found at TitleScreen (map={mapRow != null} point={pointRow != null}); nothing written");
            return;
        }
        _written = true;
        bool a = SetValue(mapRow, "Value1", TargetMap);
        bool b = SetValue(pointRow, "Value1", TargetPoint);
        Plugin.L.LogInfo($"[STARTMAP] write at TitleScreen: map={a} point={b} -> {MapKey}={mapRow.Value1},{mapRow.Value2} {PointKey}={pointRow.Value1},{pointRow.Value2}");
    }

    private static Last.Data.Master.InitializeData FindRow(string keyName)
    {
        var rows = Last.Data.Master.MasterManager.Instance.GetList<Last.Data.Master.InitializeData>();
        if (rows == null) return null;
        for (int id = 1; id <= 200; id++)
        {
            if (!rows.ContainsKey(id)) continue;
            var r = rows[id];
            if (r != null && r.KeyName == keyName) return r;
        }
        return null;
    }

    private static bool SetValue(Last.Data.Master.InitializeData row, string prop, int value)
    {
        var pi = typeof(Last.Data.Master.InitializeData).GetProperty(prop,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var setter = pi?.GetSetMethod(true);
        if (setter == null)
        {
            Plugin.L.LogWarning($"[STARTMAP] no setter found for {prop}");
            return false;
        }
        setter.Invoke(row, new object[] { value });
        return true;
    }
}
