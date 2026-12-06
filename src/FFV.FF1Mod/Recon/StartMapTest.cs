using System;
using System.Reflection;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// Mode: Off | Log | Try.
// Log: at Select and on every scene load, log the two start rows of initialize_data and
//      UserDataManager.CurrentMapId. Changes nothing.
// Try: as Log, and once, the first time the TitleScreen scene loads (rows are readable then and
//      the click is still far away), write INT_START_MAP_ID.Value1 = 1 (world map) and
//      INT_MAP_POINTIN.Value1 = 1000 (the "post-OP spawn" point on Map_10010), then read both back.
//      Value2 of both rows is never touched. Do not save during this experiment.
// Run 1 wrote at Select and the opening still played, so this run only changes the write time.
// Setters are protected in the interop, so they are called by reflection.
internal static class StartMapTest
{
    internal static string Mode = "Off";

    private const string MapKey = "INT_START_MAP_ID";
    private const string PointKey = "INT_MAP_POINTIN";
    private const int TargetMap = 1;
    private const int TargetPoint = 1000;

    private static bool _done;

    internal static void Init()
    {
        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
    }

    internal static void OnSelect()
    {
        if (Mode == "Off") return;
        try { LogRows("select"); }
        catch (Exception e) { Plugin.L.LogError($"[STARTMAP] OnSelect failed: {e}"); }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Mode == "Off") return;
        try
        {
            if (Mode == "Try" && !_done && scene.name == "TitleScreen") TryWrite();
            LogRows("scene " + scene.name);
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[STARTMAP] scene log failed: {e.Message}");
        }
    }

    private static void TryWrite()
    {
        var mapRow = FindRow(MapKey);
        var pointRow = FindRow(PointKey);
        if (mapRow == null || pointRow == null)
        {
            Plugin.L.LogWarning($"[STARTMAP] rows not found at TitleScreen (map={mapRow != null} point={pointRow != null}); nothing written");
            return;
        }
        _done = true;
        LogRows("before-write");
        bool a = SetValue(mapRow, "Value1", TargetMap);
        bool b = SetValue(pointRow, "Value1", TargetPoint);
        Plugin.L.LogInfo($"[STARTMAP] write attempted at TitleScreen: map={a} point={b}");
        LogRows("after-write");
    }

    private static void LogRows(string label)
    {
        var m = FindRow(MapKey);
        var p = FindRow(PointKey);
        Plugin.L.LogInfo($"[STARTMAP] {label}: {MapKey}=" + (m == null ? "missing" : $"{m.Value1},{m.Value2}")
                         + $"  {PointKey}=" + (p == null ? "missing" : $"{p.Value1},{p.Value2}")
                         + $"  CurrentMapId={CurMap()}");
    }

    private static string CurMap()
    {
        try { return Last.Management.UserDataManager.Instance().CurrentMapId.ToString(); }
        catch { return "n/a"; }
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
