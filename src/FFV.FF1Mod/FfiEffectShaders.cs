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
/// FFI's effect materials also arrive with every saved property at 0 (floats, colors) and no keywords: the bridge
/// prologue's birds (ef_ff1_e_017) sampled one texel of their sheet, its magenta background (tiling 0), and the
/// fountain's spray stood still (scroll 0). Each one gets FFI's saved values back from FfiEffectMaterials
/// (tools/effects/gen.py, from FFI's bundles), checked per material: effects assign theirs after the renderer shows.
/// </summary>
internal static class FfiEffectShaders
{
    private static readonly HashSet<System.IntPtr> _done = new();
    private static float _next;
    private static readonly HashSet<System.IntPtr> _checked = new();

    // an FFI effect material (FfiEffectMaterials, by name; an instance is "<name> (Instance)") whose saved properties
    // the load dropped: its floats, colors, tiling and keywords are put back, once per material
    private static void Restore(Material m)
    {
        if (m == null || !_checked.Add(m.Pointer)) return;
        string name = m.name.Replace(" (Instance)", "");
        if (!FfiEffectMaterials.Floats.TryGetValue(name, out var fl)) return;
        bool lost = false;
        foreach (var (n, v) in fl) if (m.GetFloat(n) != v) { lost = true; break; }
        if (!lost) return;
        foreach (var (n, v) in fl) m.SetFloat(n, v);
        if (FfiEffectMaterials.Colors.TryGetValue(name, out var co)) foreach (var c in co) m.SetColor(c.Name, new Color(c.R, c.G, c.B, c.A));
        if (FfiEffectMaterials.Textures.TryGetValue(name, out var tx))
            foreach (var t in tx) { m.SetTextureScale(t.Name, new Vector2(t.SX, t.SY)); m.SetTextureOffset(t.Name, new Vector2(t.OX, t.OY)); }
        if (FfiEffectMaterials.Keywords.TryGetValue(name, out var kw)) foreach (var k in kw) m.EnableKeyword(k);
        Plugin.L.LogInfo($"[EFFECTS] {m.name}: saved properties restored ({fl.Length} floats{(kw != null ? ", keywords " + string.Join(" ", kw) : "")})");
    }

    private static void Effect(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            foreach (var m in r.sharedMaterials) Restore(m);
            var pr = r.TryCast<ParticleSystemRenderer>();
            if (pr != null) Restore(pr.trailMaterial);
        }
    }

    internal static void Tick()
    {
        if (!GameContext.Ffi) return;
        // the field effects' own renderers (hidden ones too) every frame: an effect is repaired before it is drawn.
        // Looked at once a second, the bridge's birds flew in as magenta blocks first. They are not particles, so
        // every kind of renderer counts. (Repairing the bundle's materials at load does not hold: magenta throughout.)
        foreach (var e in Object.FindObjectsOfType<Last.Entity.Field.FieldEffectParticleEntity>())
        {
            if (e == null) continue;
            Effect(e.gameObject);
            var inst = e.effectEntityInstance;
            if (inst != null && !inst.transform.IsChildOf(e.transform)) Effect(inst);
        }
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1f;
        foreach (var r in Object.FindObjectsOfType<Renderer>())
        {
            if (r == null) continue;
            foreach (var m in r.sharedMaterials) Restore(m);
            var pr = r.TryCast<ParticleSystemRenderer>();
            if (pr != null) Restore(pr.trailMaterial);
        }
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
