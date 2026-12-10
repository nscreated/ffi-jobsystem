using System;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Entity.Field;
using UnityEngine;

namespace FFV.FF1Mod;

// Recon (field sprites), switch [Recon] FieldChars = Off | Log. Log-only plus one in-memory swap test:
//   F1 once the field player exists (+5 s): dump its sprite setup (asset id, SpriteAnimStructure, atlas,
//      the model's sprite cache, the animator's model, sprite names in the atlas).
//   F2 swap test: replace the entries of the player's sprite cache with FFI Warrior field sprites
//      (ff1-cache/chara/ff1/mo_ff1_p001_c00) under the same names, then UpdateSprite(true). Watch the screen.
// Never save.
internal sealed class FieldCharsProbe : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode != null && Mode.Value == "Log";
    private float _seenAt = -1f, _next;
    private int _step;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "FieldChars", "Off",
            new ConfigDescription(
                "Log = on the field, dump the player's sprite setup and try FFI field sprites on it (test only; never save).",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try { IL2CPPChainloader.AddUnityComponent<FieldCharsProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[FIELDC] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[FIELDC] " + s);

    public void Update()
    {
        if (_step >= 2 || Time.realtimeSinceStartup < _next) return;
        _next = Time.realtimeSinceStartup + 1f;
        try
        {
            var player = UnityEngine.Object.FindObjectOfType<FieldPlayer>();
            if (player == null) { _seenAt = -1f; return; }
            if (_seenAt < 0f) { _seenAt = Time.realtimeSinceStartup; return; }
            float t = Time.realtimeSinceStartup - _seenAt;
            if (_step == 0 && t >= 5f) { _step = 1; Dump(player); }
            else if (_step == 1 && t >= 10f) { _step = 2; Swap(player); }
        }
        catch (Exception e) { L("error " + e); _step = 2; }
    }

    private static void Dump(FieldPlayer p)
    {
        var a = p.AssetStructure;
        L($"F1 player '{p.name}' assetStructure {(a == null ? "null" : $"id {a.AssetId}, anim {(a.SpriteAnimStructure != null)}, sprite {(a.Sprite != null ? a.Sprite.name : "null")}")}");
        var st = a?.SpriteAnimStructure;
        var model = st?.SpriteModel;
        var atlas = model?.SpriteAtlas;
        L($"F1 model {(model != null)}; atlas {(atlas != null ? atlas.name + " spriteCount " + atlas.spriteCount : "null")}; animAsset {(st?.AnimAsset != null ? st.AnimAsset.GetIl2CppType().FullName : "null")}");
        var cache = model?.cashSpriteList;
        if (cache != null)
        {
            var sb = new StringBuilder();
            foreach (var kv in cache) sb.Append(kv.Key).Append('=').Append(kv.Value != null ? kv.Value.name + $"({kv.Value.rect.width}x{kv.Value.rect.height} pivot {kv.Value.pivot} ppu {kv.Value.pixelsPerUnit})" : "null").Append("; ");
            L($"F1 cashSpriteList {cache.Count}: {sb}");
        }
        if (atlas != null)
        {
            var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Sprite>(atlas.spriteCount);
            atlas.GetSprites(arr);
            L("F1 atlas sprites: " + string.Join(", ", Enumerable.Range(0, arr.Length).Select(i => arr[i] != null ? arr[i].name : "null")));
        }
        var an = p.SpriteAnimLastField;
        L($"F1 animator {(an != null)}; its model {(an?.spriteModel != null)} same {(an?.spriteModel != null && model != null && an.spriteModel.Pointer == model.Pointer)}; " +
          $"animAsset same {(an?.animAsset != null && st?.AnimAsset != null && an.animAsset.Pointer == st.AnimAsset.Pointer)}");
        var sr = p.GetComponentInChildren<SpriteRenderer>();
        L($"F1 renderer {(sr != null ? sr.name + " sprite " + (sr.sprite != null ? sr.sprite.name : "null") : "null")}");
    }

    private static void Swap(FieldPlayer p)
    {
        var model = p.SpriteAnimLastField?.spriteModel ?? p.AssetStructure?.SpriteAnimStructure?.SpriteModel;
        var cache = model?.cashSpriteList;
        if (cache == null) { L("F2 no sprite cache"); return; }
        var dir = Path.Combine(CacheSprites.CacheRoot, "chara", "ff1", "mo_ff1_p001_c00");
        var keys = new System.Collections.Generic.List<string>();
        foreach (var kv in cache) keys.Add(kv.Key);
        int n = 0;
        foreach (var k in keys)
        {
            // FFV keys may carry a prefix; match on the pose suffix (e.g. ..._WalkL_01 -> WalkL_01).
            var pose = new[] { "Default_00", "Default_01", "Down_00", "LookDown_00", "RightHandUp_00", "RightHandUp_01",
                               "WalkB_00", "WalkB_01", "WalkL_00", "WalkL_01" }.FirstOrDefault(x => k.EndsWith(x));
            if (pose == null) continue;
            var png = Path.Combine(dir, pose + ".png");
            if (!File.Exists(png)) continue;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(tex, File.ReadAllBytes(png));
            tex.filterMode = FilterMode.Point;
            var old = cache[k];
            var pivot = old != null ? new Vector2(old.pivot.x / old.rect.width, old.pivot.y / old.rect.height) : new Vector2(0.5f, 0f);
            float ppu = old != null ? old.pixelsPerUnit : 1f;
            var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu);
            s.name = "FFI_" + pose;
            cache[k] = s;
            n++;
        }
        L($"F2 replaced {n}/{keys.Count} cache entries");
        // Rebuild the animator from a plain dictionary: every FFV pose name -> FFI sprite (same name, else Default_00).
        var an = p.SpriteAnimLastField;
        var dic = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
        Sprite def = null;
        foreach (var k in keys) if (cache[k] != null && cache[k].name == "FFI_Default_00") def = cache[k];
        int own = 0;
        foreach (var k in keys)
        {
            var v = cache[k];
            bool ffi = v != null && v.name.StartsWith("FFI_");
            if (ffi) own++;
            dic.Add(k, ffi ? v : def ?? v);
        }
        L($"F2 SetupSpritesAnim(dict {dic.Count}, {own} FFI poses, rest Default_00)");
        try
        {
            an.SetupSpritesAnim(dic, an.animAsset, new Il2CppSystem.Collections.Generic.List<AnimAssetData>());
            p.UpdateSprite(true);
        }
        catch (Exception e) { L("F2 SetupSpritesAnim: " + e); }
        var sr = p.GetComponentInChildren<SpriteRenderer>();
        L($"F2 renderer sprite now {(sr?.sprite != null ? sr.sprite.name : "null")}");
    }
}
