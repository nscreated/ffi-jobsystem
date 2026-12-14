using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's loading icon (a crystal) instead of FFV's chocobo, in FFI mode ([Game] Current = FFI). The two games'
/// menu and window graphics are otherwise the same pictures (checked texture by texture, 2026-12-13); the loading
/// icon frames UI_FF0_LoadingIcon00..03 differ. FFV's are standalone 90x90 textures, so FFI's pixels
/// (ff1-cache/ui/common/.../UI_FF0_LoadingIconNN.png) are loaded into them in memory; FFV's files stay as they are,
/// and FFV mode never gets here. Checked every 2 s until all four are FFI's again (a texture that FFV unloads and
/// loads again comes back as FFV's).
/// </summary>
internal static class FfiLoadingIcon
{
    private const int Frames = 4;
    private static readonly Dictionary<string, Texture2D> _done = new();
    private static float _next;
    private static bool _missing;

    internal static void Tick()
    {
        if (!GameContext.Ffi || _missing || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        bool all = true;
        for (int i = 0; i < Frames; i++)
            if (!_done.TryGetValue(Name(i), out var t) || t == null) { all = false; break; }
        if (all) return;
        foreach (var tex in Resources.FindObjectsOfTypeAll<Texture2D>())
        {
            if (tex == null || !tex.name.StartsWith("UI_FF0_LoadingIcon")) continue;
            if (_done.TryGetValue(tex.name, out var had) && had == tex) continue;
            string png = Path.Combine(CacheSprites.CacheRoot, "ui", "common", "Common", "UI", "Common", "Sprites", tex.name + ".png");
            if (!File.Exists(png)) { _missing = true; Plugin.L.LogWarning($"[LOADING] missing {png} (run the extractor): FFV's icon stays"); return; }
            if (ImageConversion.LoadImage(tex, File.ReadAllBytes(png)))
            {
                tex.filterMode = FilterMode.Point;
                _done[tex.name] = tex;
                Plugin.L.LogInfo($"[LOADING] {tex.name} -> FFI's ({tex.width}x{tex.height})");
            }
        }
    }

    private static string Name(int i) => $"UI_FF0_LoadingIcon{i:00}";
}
