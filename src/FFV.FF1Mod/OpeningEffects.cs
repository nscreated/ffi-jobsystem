using System;
using UnityEngine;

namespace FFV.FF1Mod;

// The opening's screen effects (FFI system calls with no FFV counterpart; Opening.cs). First version: logged.
internal static class Effects
{
    // Sandstorm: FFI shows bg_near_sandstorm (a 128x128 tile of sand grains) as a scrolling near layer over the
    // screen (its tilemap's NearBGLayer2, which FFV does not build here); drawn on the opening's overlay.
    internal static void Sandstorm(bool on)
    {
        Opening.Sand(on);
        Plugin.L.LogInfo($"[OPENING] sandstorm {(on ? "on" : "off")}");
    }

    private static Texture2D _sandTex;
    internal static Texture2D SandTexture()
    {
        if (_sandTex != null) return _sandTex;
        string f = System.IO.Path.Combine(CacheSprites.CacheRoot, "map", "Map_Near", "map_near_opening", "bg_near_sandstorm.png");
        if (!System.IO.File.Exists(f)) { Plugin.L.LogWarning($"[OPENING] missing {f}"); return null; }
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(t, System.IO.File.ReadAllBytes(f))) return null;
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Point;
        t.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return _sandTex = t;
    }
    // Dark sky (bird view): FFI swaps its world skybox textures to the "_dark" set. FFV's bird view uses the same
    // texture names (bird_view_skybox / skyfog / fogtex_Map_10010...), so every material slot holding one of
    // them gets FFI's dark texture (ff1-cache/opening/skybox, extracted from FFI's world_skybox); restored after.
    private static readonly System.Collections.Generic.List<(Material m, string prop, Texture tex)> _skySwaps = new();
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D> _darkSky = new();

    // The call comes before the switch to bird view (whose materials may not exist yet): while wanted, new
    // bird-view textures are swapped every quarter second (Opening's tick calls SkyTick).
    private static bool _darkWanted;
    private static float _nextSkyScan;
    private static readonly System.Collections.Generic.HashSet<IntPtr> _skyDone = new();

    internal static void DarkSky(bool on)
    {
        _darkWanted = on;
        if (on) { _nextSkyScan = 0f; SkyTick(); }
        else
        {
            if (_skySwaps.Count > 0) Plugin.L.LogInfo($"[OPENING] dark sky: {_skySwaps.Count} textures restored");
            try { foreach (var (m, prop, tex) in _skySwaps) if (m != null) m.SetTexture(prop, tex); }
            catch (Exception e) { Plugin.L.LogWarning("[OPENING] dark sky: " + e.Message); }
            _skySwaps.Clear();
            _skyDone.Clear();
        }
        Plugin.L.LogInfo($"[OPENING] dark sky {(on ? "on" : "off")}");
    }

    internal static void SkyTick()
    {
        if ((!_darkWanted && !_stormWanted) || Time.unscaledTime < _nextSkyScan) return;
        _nextSkyScan = Time.unscaledTime + 0.25f;
        if (_stormWanted) StormScan();
        if (!_darkWanted) return;
        try
        {
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || _skyDone.Contains(m.Pointer)) continue;
                foreach (var prop in m.GetTexturePropertyNames())
                {
                    var t = m.GetTexture(prop);
                    if (t == null || !t.name.StartsWith("bird_view_") || t.name.EndsWith("_dark")) continue;
                    var dark = DarkSkyTexture(t.name);
                    if (dark == null) { Plugin.L.LogWarning($"[OPENING] dark sky: no dark texture for {t.name}"); _skyDone.Add(m.Pointer); continue; }
                    _skySwaps.Add((m, prop, t));
                    m.SetTexture(prop, dark);
                    _skyDone.Add(m.Pointer);
                }
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("[OPENING] dark sky: " + e.Message); _darkWanted = false; }
    }

    // bird_view_skybox_Map_10010(_normal) -> bird_view_skybox_Map_10010_dark.png
    private static Texture2D DarkSkyTexture(string name)
    {
        string kind = name.StartsWith("bird_view_skybox") ? "skybox" : name.StartsWith("bird_view_skyfog") ? "skyfog" : name.StartsWith("bird_view_fogtex") ? "fogtex" : null;
        if (kind == null) return null;
        if (_darkSky.TryGetValue(kind, out var have)) return have;
        string f = System.IO.Path.Combine(CacheSprites.CacheRoot, "opening", "skybox", $"bird_view_{kind}_Map_10010_dark.png");
        Texture2D t = null;
        if (System.IO.File.Exists(f))
        {
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = $"bird_view_{kind}_Map_10010_dark" };
            if (!ImageConversion.LoadImage(t, System.IO.File.ReadAllBytes(f))) t = null;
            else { t.wrapMode = TextureWrapMode.Clamp; t.hideFlags = HideFlags.DontUnloadUnusedAsset; }
        }
        return _darkSky[kind] = t;
    }

    // Stormy sea: FFI's world water uses the same shader as FFV's (Last/WorldmapFarBgWarterSurfaceShader on the
    // far background); FFI's opening darkens it and makes it choppy. Values matched to the FFI recording
    // (sea colour at the same moment, measured and tuned against FFI's frame at 18 s); restored on "normal sea".
    private const string WaterShader = "Last/WorldmapFarBgWarterSurfaceShader";
    private static readonly Color StormTint = new(0.14f, 0.24f, 0.26f, 1f);
    private static readonly string[] Colors = { "_OceanBaseColor", "_OceanAddColor", "_FreshBaseColor", "_FreshAddColor" };   // sea and rivers
    // speeds x3 (rough water); _SubSolarRadius x6: light spread evenly (FFI's stormy sea has no bright patch; 0 = unlit)
    private static readonly (string name, float k)[] Speeds = { ("_OceanScrollSpeed", 3f), ("_OceanDisplacementSpeed", 3f), ("_WaveSpeed", 3f), ("_SubSolarRadius", 6f) };
    // every material with the water shader (the bird view has its own instance): originals kept per material;
    // while on, new instances are picked up every quarter second (SkyTick)
    private static bool _stormWanted;
    private static readonly System.Collections.Generic.Dictionary<IntPtr, (Material m, Color[] colors, float[] floats)> _storm = new();

    internal static void StormySea(bool on)
    {
        _stormWanted = on;
        if (on) StormScan();
        else
        {
            try
            {
                foreach (var (m, colors, floats) in _storm.Values)
                {
                    if (m == null) continue;
                    for (int c = 0; c < Colors.Length; c++) m.SetColor(Colors[c], colors[c]);
                    for (int f = 0; f < Speeds.Length; f++) m.SetFloat(Speeds[f].name, floats[f]);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[OPENING] stormy sea: " + e.Message); }
            _storm.Clear();
        }
        Plugin.L.LogInfo($"[OPENING] stormy sea {(on ? "on" : "off")}");
    }

    private static void StormScan()
    {
        try
        {
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.shader == null || m.shader.name != WaterShader || _storm.ContainsKey(m.Pointer)) continue;
                var colors = new Color[Colors.Length];
                var floats = new float[Speeds.Length];
                for (int c = 0; c < Colors.Length; c++) { colors[c] = m.GetColor(Colors[c]); m.SetColor(Colors[c], colors[c] * StormTint); }
                for (int f = 0; f < Speeds.Length; f++) { floats[f] = m.GetFloat(Speeds[f].name); m.SetFloat(Speeds[f].name, floats[f] * Speeds[f].k); }
                _storm[m.Pointer] = (m, colors, floats);
                Plugin.L.LogInfo($"[OPENING] stormy sea: {m.name}");
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("[OPENING] stormy sea: " + e.Message); _stormWanted = false; }
    }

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
