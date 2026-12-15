using System.Collections.Generic;
using UnityEngine;

namespace FFV.FF1Mod.Recon;

/// <summary>Test only (file tmp/pink_probe): every few seconds, logs each renderer drawn magenta: a material whose
/// shader is Unity's error shader or unsupported, or no material. Names the object, its parents, the material,
/// shader and texture, once per object.</summary>
internal static class PinkProbe
{
    private static readonly HashSet<int> _seen = new();
    private static readonly HashSet<System.IntPtr> _mats = new();
    private static float _next;
    internal static bool On => AutoTest.On && System.IO.File.Exists("/home/jeff/.claude/jobs/92afb078/tmp/pink_probe");

    internal static void Tick()
    {
        if (!On || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        foreach (var r in Object.FindObjectsOfType<Renderer>())
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            var m = r.sharedMaterial;
            var sh = m != null ? m.shader : null;
            bool bad = m == null ? false : (sh == null || !sh.isSupported || sh.name.Contains("InternalError") || System.IO.File.Exists("/home/jeff/.claude/jobs/92afb078/tmp/pink_all"));
            if (!bad || !_seen.Add(r.GetInstanceID())) continue;
            string path = r.gameObject.name;
            for (var t = r.transform.parent; t != null && path.Length < 200; t = t.parent) path = t.name + "/" + path;
            string tex = "-";
            try { tex = m?.mainTexture?.name ?? "-"; } catch { }
            if (r is SpriteRenderer sr && sr.sprite != null) tex += " sprite " + sr.sprite.name + " (" + sr.sprite.texture?.name + ")";
            if (m != null && sh != null && sh.name.Contains("LastEffect") && _mats.Add(m.Pointer))
            {
                var pr = new System.Text.StringBuilder();
                for (int i = 0; i < sh.GetPropertyCount(); i++)
                {
                    var n = sh.GetPropertyName(i); var ty = sh.GetPropertyType(i);
                    if (ty == UnityEngine.Rendering.ShaderPropertyType.Float || ty == UnityEngine.Rendering.ShaderPropertyType.Range) pr.Append($" {n}={m.GetFloat(n)}");
                    else if (ty == UnityEngine.Rendering.ShaderPropertyType.Texture) pr.Append($" {n}={m.GetTexture(n)?.name}");
                    else if (ty == UnityEngine.Rendering.ShaderPropertyType.Color) pr.Append($" {n}={m.GetColor(n)}");
                }
                Plugin.L.LogInfo($"[PINK] material {m.name}: keywords [{string.Join(",", m.shaderKeywords)}] queue {m.renderQueue};{pr}");
            }
            Plugin.L.LogInfo($"[PINK] {r.GetIl2CppType().Name} {path}: material {m?.name ?? "none"} shader {sh?.name ?? "none"} supported {sh?.isSupported}; texture {tex}");
        }
    }
}
