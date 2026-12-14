using System.Collections.Generic;
using UnityEngine;

namespace FFV.FF1Mod;

/// <summary>
/// Corneria's fountain (ef_ff1_m_008) drew solid magenta (playthrough note 2026-12-13). Its two particle systems draw
/// only trails (render mode None), and a trail draws with the renderer's trail material: FFI's original material,
/// which FFV's effect code never prepares (no shader keywords). FFV prepares the first slot (an instance with the
/// material's keywords: BASE_TO_ALPHA, PIXELATE, PREMULTIPLYALPHA, SCROLL). Ruled out on the way: the shader
/// (FFV's own Last/LastEffectMaster, supported), the keywords of the first slot, the texture (a normal noise), and
/// even Unity's Sprites/Default on the first slot: all still magenta, since the trail drew with the other material.
/// Fix: a trails particle renderer whose trail material is the unprepared original gets a copy of the prepared one
/// (the prepared instance itself drew nothing as a trail; a copy draws FFI's spray, as the opening's crystal
/// effect needed copies too). Checked once a second on the field, each renderer once.
/// </summary>
internal static class FfiEffectShaders
{
    private static readonly HashSet<System.IntPtr> _done = new();
    private static float _next;

    internal static void Tick()
    {
        if (!GameContext.Ffi || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1f;
        foreach (var r in Object.FindObjectsOfType<ParticleSystemRenderer>())
        {
            if (r == null || !_done.Add(r.Pointer)) continue;
            var mats = r.sharedMaterials;
            var trail = r.trailMaterial;
            if (mats.Length != 2 || trail == null || mats[0] == null || trail.Pointer == mats[0].Pointer) continue;
            if (trail.shaderKeywords.Length > 0 || mats[0].shaderKeywords.Length == 0) continue;
            Plugin.L.LogInfo($"[EFFECTS] {r.transform.parent?.parent?.name}/{r.name}: trail material {trail.name} -> a copy of the prepared {mats[0].name}");
            r.trailMaterial = new Material(mats[0]);       // a copy: the shared instance itself draws nothing as a trail
        }
    }
}
