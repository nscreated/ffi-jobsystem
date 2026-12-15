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
/// The bridge prologue's birds (ef_ff1_e_017, sprite renderers) drew as magenta squares: their material arrives with
/// every LastEffectMaster property at 0, tiling (_TileX/_TileY) included, so each pixel samples one corner texel of
/// the sheet, its magenta background. Such a material is rebuilt from the shader's defaults with its own texture
/// (one copy per original material).
/// </summary>
internal static class FfiEffectShaders
{
    private static readonly HashSet<System.IntPtr> _done = new();
    private static float _next;
    private static readonly HashSet<System.IntPtr> _okMats = new();
    private static readonly Dictionary<System.IntPtr, Material> _rebuilt = new();

    // an FFI effect material whose LastEffectMaster properties all came in as 0 (tiling 0 = one texel)
    private static bool Zeroed(Material m) =>
        m != null && m.shader != null && m.shader.name == "Last/LastEffectMaster" && m.mainTexture != null &&
        m.GetFloat("_TileX") == 0f && m.GetFloat("_TileY") == 0f && m.GetFloat("_NoiseScale") == 0f;   // defaults 1, 1, 1
    // (HasProperty("_TileX") is false on such a material, though its shader has the property)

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
        foreach (var r in Object.FindObjectsOfType<SpriteRenderer>())
        {
            if (r == null) continue;
            var m = r.sharedMaterial;
            // per material, not per renderer: the effect assigns its material after the renderer first shows
            if (m == null || _okMats.Contains(m.Pointer)) continue;
            if (!_rebuilt.ContainsKey(m.Pointer) && !Zeroed(m)) { _okMats.Add(m.Pointer); continue; }
            if (!_rebuilt.TryGetValue(m.Pointer, out var fixedMat))
            {
                fixedMat = new Material(m.shader) { name = m.name + " (defaults)", mainTexture = m.mainTexture, renderQueue = m.renderQueue };
                _rebuilt[m.Pointer] = fixedMat;
                _okMats.Add(fixedMat.Pointer);
                Plugin.L.LogInfo($"[EFFECTS] {r.transform.parent?.name}/{r.name}: material {m.name} has zero tiling -> rebuilt from {m.shader.name}'s defaults");
            }
            r.sharedMaterial = fixedMat;
        }
    }
}
