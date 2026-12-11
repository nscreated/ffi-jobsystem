using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI's effect dependencies, opened once for everything that loads FFI effect bundles (the opening's crystal effect,
// FfiEffect; the battle spell effects, FfiBattleEffects): FFI's effects meshes and textures (ff1-cache/opening,
// copied by the extractor). The third dependency, the shader CAB, is the same in FFV and already loaded.
// Unity refuses to open a bundle twice, so nobody else opens these.
internal static class FfiDeps
{
    private static readonly string[] Files = { "ffi_effects_meshes.bundle", "ffi_effects_textures.bundle" };
    private static readonly List<AssetBundle> _bundles = new();
    private static bool _tried, _ok;

    internal static bool Load()
    {
        if (_tried) return _ok;
        _tried = true;
        string dir = Path.Combine(CacheSprites.CacheRoot, "opening");
        foreach (var d in Files)
        {
            string f = Path.Combine(dir, d);
            var b = File.Exists(f) ? AssetBundle.LoadFromFile(f) : null;
            if (b == null) { Plugin.L.LogWarning($"[FFIDEPS] could not open {f} (run the extractor)"); return _ok = false; }
            _bundles.Add(b);
        }
        Plugin.L.LogInfo("[FFIDEPS] FFI effects meshes and textures open");
        return _ok = true;
    }
}
