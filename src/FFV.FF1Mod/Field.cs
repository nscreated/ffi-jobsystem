using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Entity.Field;
using UnityEngine;

namespace FFV.FF1Mod;

/// <summary>
/// The field's objects without scene scans. FindObjectOfType walks every object in the game: about 15 ms a call with
/// FFI's world map loaded (Ryzen 6800U), a whole frame at 60 fps, so nothing that runs during play may use it, not
/// even twice a second. The map is found once and kept; the player and the entities come from its controller, and the
/// field effects announce themselves (a hook on their Init).
/// </summary>
internal static class Field
{
    private static FieldMap? _map;
    private static float _nextFind;

    /// <summary>The field, or null while it is absent or hidden (battles, the title), as FindObjectOfType gives.</summary>
    internal static FieldMap? Map
    {
        get
        {
            if (_map != null) return _map.gameObject.activeInHierarchy ? _map : null;
            _map = null;
            if (Time.unscaledTime < _nextFind) return null;
            _nextFind = Time.unscaledTime + 0.25f;
            return _map = UnityEngine.Object.FindObjectOfType<FieldMap>();
        }
    }

    internal static Last.Map.FieldController? Controller => Map?.fieldController;

    /// <summary>The player, or null while hidden (events show a stand-in instead).</summary>
    internal static FieldPlayer? Player
    {
        get
        {
            var p = Controller?.player;
            return p != null && p.gameObject.activeInHierarchy ? p : null;
        }
    }

    // ---- effects ----
    private static readonly List<FieldEffectParticleEntity> _effects = new();

    internal static void Patch() =>
        new Harmony(Plugin.Guid + ".field").Patch(AccessTools.Method(typeof(FieldEffectParticleEntity), nameof(FieldEffectParticleEntity.Init),
            new[] { typeof(GameObject), typeof(string), typeof(int), typeof(bool), typeof(TextureWrapMode) }),
            postfix: new HarmonyMethod(typeof(Field), nameof(EffectInit)));

    private static void EffectInit(FieldEffectParticleEntity __instance)
    {
        try
        {
            foreach (var e in _effects) if (e.Pointer == __instance.Pointer) return;
            _effects.Add(__instance);
        }
        catch (Exception e) { Plugin.L.LogWarning("[FIELD] effect: " + e.Message); }
    }

    /// <summary>The field effects that are there (hidden ones too).</summary>
    internal static List<FieldEffectParticleEntity> Effects
    {
        get
        {
            for (int i = _effects.Count - 1; i >= 0; i--) if (_effects[i] == null) _effects.RemoveAt(i);
            return _effects;
        }
    }
}

/// <summary>
/// Tells whether FFV's asset table changed since it was last checked, so our addresses (over 1,300) are compared with
/// it only then and not every frame (about 3 ms a pass). The dictionary's own counters move with every add, remove
/// and replacement.
/// </summary>
internal sealed class AssetWatch
{
    private (IntPtr, int, int, int, int) _seen;

    private static (IntPtr, int, int, int, int) State(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Object> d, int ours) =>
        (d.Pointer, d.version, d.count, d.freeCount, ours);

    /// <summary>ours: how many addresses we keep in it (more of them: check again).</summary>
    internal bool Changed(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Object> d, int ours) => State(d, ours) != _seen;
    internal void Checked(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Object> d, int ours) => _seen = State(d, ours);
    internal void Reset() => _seen = default;
}
