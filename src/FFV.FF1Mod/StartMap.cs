using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace FFV.FF1Mod;

// Mode: Off | Log | WorldMap.
// WorldMap: when the TitleScreen scene loads (initialize_data is readable and the new-game click is
//           still far away), write INT_START_MAP_ID.Value1 = 1 (Map_10010, world map) and
//           INT_MAP_POINTIN.Value1 = 1000 (the post-opening spawn point on Map_10010). The stock
//           flow then skips the unskippable opening and starts on the world map on foot.
//           Confirmed in run 2 (tag m2-startmap). Value2 of both rows is never touched.
//           Needs no Hold. Do not save while testing: story flags are not set the way a normal game has them.
// Log:      no writes; only the position log below.
// Both modes: after the FieldMap scene loads, log the player's position once a second for 6 seconds.
// No Harmony hooks. Setters are protected in the interop, so they are called by reflection.
internal static class StartMap
{
    internal static string Mode = "Off";

    private const string MapKey = "INT_START_MAP_ID";
    private const string PointKey = "INT_MAP_POINTIN";
    // FFI world: its own map 1001; AutoTest can override (e.g. FFV's map 1 with the FFI map active)
    private static int TargetMap => AutoTest.StartMap > 0 ? AutoTest.StartMap : WorldMap.On ? WorldMap.MapId : 1;
    private static int TargetPoint => AutoTest.StartPoint > 0 ? AutoTest.StartPoint : TargetMap == WorldMap.MapId ? WorldMap.StartPoint : 1000;   // FFI world: outside Corneria

    private static bool _written;
    internal static bool FieldLoaded;

    internal static void Init()
    {
        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Mode == "Off") return;
        try
        {
            if (scene.name == "TitleScreen" && Mode == "WorldMap" && !_written) Write();
            if (scene.name == "FieldMap" && !FieldLoaded && AutoTest.On)
                FfiFlags.TestSet(AutoTest.Flags?.Value ?? "");   // test FLAGS before the start map's entry script runs
                Recon.EncountProbe.Ko();                         // test KO before the lead sprite is chosen
            if (scene.name == "FieldMap") FieldLoaded = true;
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

// Logs the player's position after the field loads. Polls once per second, then stops.
public class StartMapWatch : MonoBehaviour
{
    public StartMapWatch(IntPtr ptr) : base(ptr) { }

    private Last.Entity.Field.FieldPlayer _player;
    private float _next;
    private int _logsLeft = 6;

    private void Update()
    {
        if (StartMap.Mode == "Off" || !StartMap.FieldLoaded || _logsLeft <= 0) return;
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1f;
        try
        {
            if (_player == null)
            {
                var all = Resources.FindObjectsOfTypeAll<Last.Entity.Field.FieldPlayer>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].gameObject.scene.IsValid()) { _player = all[i]; break; }
                }
                if (_player == null) return;
                Plugin.L.LogInfo($"[STARTMAP {Time.realtimeSinceStartup:F2}] player cached: {_player.gameObject.name}");
            }
            var p = _player.GetEntityPosition();
            var t = _player.transform.position;
            _logsLeft--;
            Plugin.L.LogInfo($"[STARTMAP {Time.realtimeSinceStartup:F2}] player entityPos=({p.x:F1},{p.y:F1}) transform=({t.x:F1},{t.y:F1},{t.z:F1}) mapId={CurMap()}");
        }
        catch (Exception e)
        {
            _logsLeft--;
            Plugin.L.LogWarning($"[STARTMAP] position read failed: {e.Message}");
        }
    }

    private static string CurMap()
    {
        try { return Last.Management.UserDataManager.Instance().CurrentMapId.ToString(); }
        catch { return "n/a"; }
    }
}
