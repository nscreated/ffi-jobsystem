using System;
using UnityEngine;

namespace FFV.FF1Mod;

// The opening's screen effects (FFI system calls with no FFV counterpart; Opening.cs). First version: logged.
internal static class Effects
{
    internal static void Sandstorm(bool on) => Plugin.L.LogInfo($"[OPENING] sandstorm {(on ? "on" : "off")}");
    internal static void StormySea(bool on) => Plugin.L.LogInfo($"[OPENING] stormy sea {(on ? "on" : "off")}");
    internal static void DarkSky(bool on) => Plugin.L.LogInfo($"[OPENING] dark sky {(on ? "on" : "off")}");

    // The crystal effect renders into a camera's texture; FFV would show it on a board on the map at (0,0),
    // below the fades. FFI shows this screen effect over the whole screen, so the texture is shown on our
    // overlay (Opening's canvas, drawn after every camera) while the script is between its effect call and
    // its white fade-out.
    // FFI's materials draw nothing as loaded from its bundle (shader Last/LastEffectMaster, the shader CAB that
    // FFV also has); a copy of each material draws correctly (seen with a render-texture dump), so every renderer
    // of the effect gets a copy once.
    private static readonly System.Collections.Generic.HashSet<IntPtr> _fixed = new();
    private static int _bgLogs;
    internal static Texture CrystalTexture()
    {
        foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEffectParticleEntity>())
        {
            var rt = e.renderCamera != null ? e.renderCamera.targetTexture : null;
            if (rt == null || e.effectEntityInstance == null || !e.isPlaying) continue;
            // the texture is shown on the overlay, not blended into the map: clear to opaque black so the
            // premultiplied crystals keep full alpha
            if (e.renderCamera.backgroundColor != Color.black || e.renderCamera.clearFlags != CameraClearFlags.SolidColor)
            {
                if (_bgLogs++ < 5) Plugin.L.LogInfo($"[OPENING?] effect camera clear {e.renderCamera.clearFlags} {e.renderCamera.backgroundColor} -> black (frame {Time.frameCount})");
                e.renderCamera.clearFlags = CameraClearFlags.SolidColor;
                e.renderCamera.backgroundColor = Color.black;
            }
            int n = 0;
            foreach (var r in e.effectEntityInstance.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (_fixed.Contains(r.Pointer)) continue;
                _fixed.Add(r.Pointer);
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || !m.shader.isSupported) continue;
                r.sharedMaterial = new Material(m);
                n++;
            }
            if (n > 0) Plugin.L.LogInfo($"[OPENING] crystal effect: {n} materials copied");
            return rt;
        }
        return null;
    }
}

// FFI's crystal effect for the opening (screen effect entity 144 -> mapobject 1184 = ef_ff1_e_015).
// FFV has no such effect: FFI's bundle (ff1-cache/opening/ef_ff1_e_015.bundle) is opened with LoadFromFile
// after the two FFI bundles it depends on (effects meshes / textures; the third dependency, the shader CAB, is
// the same in FFV and already loaded). Its assets go into FFV's path table (group ef_ff1_e_015, FFI's keys)
// and into ResourceManager.completeAssetDic, so FFV's own loader finds them, like FfiMusic does for music.
internal static class FfiEffect
{
    internal const int MapObject = 1184;   // 1000 + FFI mapobject 184
    private const string Name = "ef_ff1_e_015", Folder = "Assets/GameAssets/Common/Res/Effects/Event/EF_FF1_E_015/";
    private static readonly string[] Keys =
    {
        "Animation/A_EF_FF1_E_015", "Animation/AC_EF_FF1_E_015",
        "Materials/EF_FF1_E_015_00", "Materials/EF_FF1_E_015_01", "Materials/EF_FF1_E_015_02", "Materials/EF_FF1_E_015_03",
        "Materials/EF_FF1_E_015_04", "Materials/EF_FF1_E_015_05", "Materials/EF_FF1_E_015_06", "Materials/EF_FF1_E_015_07",
        "Materials/EF_FF1_E_015_08", "Prefabs/EF_FF1_E_015", "Prefabs/EffectPrefab",
    };
    private static readonly string[] Deps = { "ffi_effects_meshes.bundle", "ffi_effects_textures.bundle" };
    internal static bool Ready;
    private static readonly System.Collections.Generic.Dictionary<string, UnityEngine.Object> _assets = new();
    private static readonly System.Collections.Generic.List<AssetBundle> _bundles = new();

    // Opens the bundles and registers the assets (needs the path table). True if the effect is usable.
    private static bool _loaded;
    internal static bool Load()
    {
        if (_loaded) return Ready;
        var rm = Last.Management.ResourceManager.Instance;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
        if (rm?.completeAssetDic == null || pm == null) return false;
        _loaded = true;
        try
        {
            string dir = System.IO.Path.Combine(CacheSprites.CacheRoot, "opening");
            foreach (var d in Deps)
            {
                string f = System.IO.Path.Combine(dir, d);
                var b = System.IO.File.Exists(f) ? AssetBundle.LoadFromFile(f) : null;
                if (b == null) { Plugin.L.LogWarning($"[OPENING] effect: could not open {f} (run the extractor)"); return false; }
                _bundles.Add(b);
            }
            string file = System.IO.Path.Combine(dir, Name + ".bundle");
            var eb = System.IO.File.Exists(file) ? AssetBundle.LoadFromFile(file) : null;
            if (eb == null) { Plugin.L.LogWarning($"[OPENING] effect: could not open {file}"); return false; }
            _bundles.Add(eb);
            var names = eb.GetAllAssetNames();
            Plugin.L.LogInfo($"[OPENING] effect bundle: {names.Length} names, e.g. {(names.Length > 0 ? names[0] : "-")}");
            var group = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            int found = 0;
            foreach (var key in Keys)
            {
                string address = Folder + key, lower = address.ToLowerInvariant() + ".";
                string full = null;
                foreach (var n in names) if (n.ToLowerInvariant().StartsWith(lower)) { full = n; break; }
                var obj = full != null ? eb.LoadAsset(full, Il2CppInterop.Runtime.Il2CppType.Of<UnityEngine.Object>()) : null;
                group[key] = address;
                if (obj == null) { Plugin.L.LogWarning($"[OPENING] effect: {key} not in the bundle"); continue; }
                obj.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _assets[address] = obj;
                found++;
            }
            Ready = found == Keys.Length;
            Plugin.L.LogInfo($"[OPENING] effect {Name}: {found}/{Keys.Length} assets{(Ready ? "" : " - effect left out")}");
            if (!Ready) return false;
            if (!pm.ContainsKey(Name)) pm.Add(Name, group);
            Keep();
        }
        catch (Exception e) { Plugin.L.LogError("[OPENING] effect: " + e); Ready = false; }
        return Ready;
    }

    // the mapobject row (needs the master data); true when done or not needed
    private static bool _row;
    internal static bool Ensure()
    {
        if (!Ready) return true;
        Keep();
        if (_row) return true;
        var mo = Last.Data.Master.MasterManager.Instance?.GetList<Last.Data.Master.Mapobject>();
        if (mo == null || mo.Count == 0) return false;
        if (!mo.ContainsKey(MapObject)) mo.Add(MapObject, new Last.Data.Master.Mapobject($"{MapObject},{Name},0,None"));
        _row = true;
        Plugin.L.LogInfo($"[OPENING] mapobject {MapObject} = {Name}");
        return true;
    }

    private static void Keep()
    {
        var dic = Last.Management.ResourceManager.Instance?.completeAssetDic;
        if (dic == null) return;
        foreach (var kv in _assets)
        {
            if (!dic.ContainsKey(kv.Key)) dic.Add(kv.Key, kv.Value);
            else if (dic[kv.Key] == null || dic[kv.Key].Pointer != kv.Value.Pointer) dic[kv.Key] = kv.Value;
        }
    }
}
