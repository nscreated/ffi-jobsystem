using System;
using Il2CppSystem.Input;
using Last.Interpreter;
using UnityEngine;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's 展望台を覗く (look through the observatory window: Flying Fortress, Map_30111_3 sc_e_0050 ->
/// Map_40002 sc_e_0050_1). The view is the map itself: Map_40002's far background, the world seen from the sky
/// (map_far_sc_e_0050, Map_40002_worldmap). The call waits while the player looks: until a key is pressed
/// (after MinShow) or MaxShow; then the script fades out and goes back (sc_e_0050_2).
/// </summary>
internal static class FfiObservatory
{
    private const float MinShow = 1.5f, MaxShow = 15f;
    private static float _start = -1f;

    internal static int Call(MainCore mc)
    {
        try
        {
            if (_start < 0f) { _start = Time.unscaledTime; Plugin.L.LogInfo("[OBSERVATORY] the world through the window"); }
            float t = Time.unscaledTime - _start;
            bool key = t > MinShow && InputListener.Instance != null && InputListener.Instance.AnyKeyDown();
            if (!key && t < MaxShow) return Core.Blank;
            Plugin.L.LogInfo($"[OBSERVATORY] closed after {t:F1} s{(key ? "" : " (time)")}");
            _start = -1f;
            return Core.Next;
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[OBSERVATORY] " + e);
            _start = -1f;
            return Core.Next;
        }
    }
}
