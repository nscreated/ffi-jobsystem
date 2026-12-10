using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Battle sprite groups from BepInEx/ff1-cache (written by tools/extractor) made visible to FFV under their
// own names (e.g. bc_ff1_p001), next to FFV's groups; FFV's own sprites are never touched.
// Recipe (docs/RECENT-FINDINGS.md, "stage A"): per variant ("", "_o", "_z", poses as in FFV's template group)
//   1. Sprite objects in ResourceManager.completeAssetDic under
//      Assets/GameAssets/Serial/Res/Chara/Battle/<GROUP UPPER>/<Pose>,
//   2. the group in AssetBundlePathMatch.originalData (pose -> that address),
//   3. the group in CharacterAssetLoader.SpriteList (pose -> pose).
// The caller then rebuilds CharacterAssetNameProvider after its character_asset rows exist.
internal static class CacheSprites
{
    private const string Template = "bc_ff5_p001_j07";      // FFV group whose variants/poses we mirror
    private static readonly string[] Variants = { "", "_o", "_z" };
    private static readonly HashSet<string> Done = new();
    private static readonly Dictionary<string, Sprite> Loaded = new();   // png path -> sprite

    internal static string CacheRoot => Path.Combine(BepInEx.Paths.BepInExRootPath, "ff1-cache");

    // group like "bc_ff1_p001" or "bc_ff3_p016"; the cache folder is chara/<ff1|ff3>/<group>/.
    internal static bool RegisterBattleGroup(string group)
    {
        if (Done.Contains(group)) return true;
        var game = group.Length > 5 ? group.Substring(3, 3) : "";   // "ff1" / "ff3"
        var dir = Path.Combine(CacheRoot, "chara", game, group);
        if (!Directory.Exists(dir))
        {
            Plugin.L.LogWarning($"[SPRITES] missing {dir} (run the extractor)");
            return false;
        }
        var rm = ResourceManager.Instance;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance;
        var cl = Last.Data.CharacterAssetLoader.Instance();
        if (rm?.completeAssetDic == null || pm?.originalData == null || cl?.SpriteList == null)
        {
            Plugin.L.LogWarning("[SPRITES] asset managers not ready");
            return false;
        }
        int n = 0;
        foreach (var v in Variants)
        {
            string src = Template + v, dst = group + v;
            if (!pm.originalData.ContainsKey(src)) continue;
            var paths = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            foreach (var kv in pm.originalData[src])
            {
                string pose = kv.Key;
                string address = $"Assets/GameAssets/Serial/Res/Chara/Battle/{dst.ToUpperInvariant()}/{pose}";
                var sprite = Load(dir, pose);
                if (sprite == null) continue;
                if (!rm.completeAssetDic.ContainsKey(address)) rm.completeAssetDic.Add(address, sprite);
                paths.Add(pose, address);
                n++;
            }
            if (!pm.originalData.ContainsKey(dst)) pm.originalData.Add(dst, paths);
            if (cl.SpriteList.ContainsKey(src) && !cl.SpriteList.ContainsKey(dst))
            {
                var poses = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
                foreach (var kv in cl.SpriteList[src]) poses.Add(kv.Key, kv.Value);
                cl.SpriteList.Add(dst, poses);
            }
        }
        Done.Add(group);
        Plugin.L.LogInfo($"[SPRITES] {group}: {n} sprites registered");
        return n > 0;
    }

    // The pose's PNG (FFI/FFIII have no _o/_z variants: the same pose serves all three); Default_00 if missing.
    private static Sprite Load(string dir, string pose)
    {
        string png = Path.Combine(dir, pose + ".png");
        if (!File.Exists(png)) png = Path.Combine(dir, "Default_00.png");
        return LoadPng(png, pose);
    }

    // A PNG from the cache as a point-filtered Sprite (pivot bottom-centre, 1 ppu), cached per path.
    internal static Sprite LoadPng(string png, string name)
    {
        if (!File.Exists(png)) return null;
        if (Loaded.TryGetValue(png, out var s) && s != null) return s;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(png))) return null;
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.name = name;
        tex.hideFlags = HideFlags.HideAndDontSave;
        s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), 1f);
        s.name = name;
        s.hideFlags = HideFlags.HideAndDontSave;
        Loaded[png] = s;
        return s;
    }

    // Suggested-name pool from the extractor (chara/ff1/names.json), or a small built-in list.
    internal static string[] NamePool()
    {
        try
        {
            var path = Path.Combine(CacheRoot, "chara", "ff1", "names.json");
            if (File.Exists(path))
            {
                var names = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), "\"([^\"]+)\"")
                    .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
                if (names.Length > 0) return names;
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("[SPRITES] names.json: " + e.Message); }
        return new[] { "Aric", "Bela", "Cole", "Dara", "Evan", "Fern", "Gale", "Hana" };
    }
}
