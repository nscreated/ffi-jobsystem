using System;
using System.Collections.Generic;
using System.IO;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI music, added next to FFV's (nothing of FFV's is replaced):
//   - ff1-cache/audio/ff1_bgm.bundle is FFI's own BGM bundle (copied by the extractor; same Unity
//     version as FFV), opened with AssetBundle.LoadFromFile;
//   - a new path-table group "ff1_bgm" mirrors FFV's "ff5_bgm" entries for the track it stands in for,
//     and the FFI TextAssets go into ResourceManager.completeAssetDic under the matching addresses;
//   - a new bgm_asset row (1000 + FFI's bgm id) names the track.
// FFV's rows, group and track stay as they are.
internal static class FfiMusic
{
    private const string FfvGroup = "ff5_bgm", FfiGroup = "ff1_bgm";

    // FFI world map: FFI bgm 70 = SWAV_BGM_FF1_04 (stands in for FFV's SWAV_BGM_FF5_03, bgm 2)
    internal const int WorldBgm = 1070;
    private static readonly (int id, string ffi, string ffv)[] Tracks = { (WorldBgm, "FF1_04", "FF5_03") };

    private static AssetBundle? _bundle;
    private static bool _done, _failed;
    internal static bool Ready => _done;
    internal static bool Failed => _failed;

    // Call until it returns true (managers ready); afterwards Ready says whether the tracks exist.
    internal static bool Ensure()
    {
        if (_done || _failed) return true;
        try
        {
            var rm = ResourceManager.Instance;
            var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
            var bgm = Last.Data.Master.MasterManager.Instance?.GetList<Last.Data.Master.BgmAsset>();
            if (rm?.completeAssetDic == null || pm == null || bgm == null || bgm.Count == 0) return false;
            if (!pm.ContainsKey(FfvGroup)) { Plugin.L.LogWarning($"[MUSIC] path table has no {FfvGroup}"); _failed = true; return true; }

            string file = Path.Combine(CacheSprites.CacheRoot, "audio", FfiGroup + ".bundle");
            if (!File.Exists(file)) { Plugin.L.LogWarning($"[MUSIC] missing {file} (run the extractor)"); _failed = true; return true; }
            _bundle ??= AssetBundle.LoadFromFile(file);
            if (_bundle == null) { Plugin.L.LogWarning($"[MUSIC] could not open {file}"); _failed = true; return true; }

            var ffv = pm[FfvGroup];
            var group = pm.ContainsKey(FfiGroup) ? pm[FfiGroup] : new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
            int added = 0;
            foreach (var (id, ffi, ffvName) in Tracks)
            {
                foreach (var kv in ffv)
                {
                    if (!kv.Key.Contains(ffvName)) continue;
                    string key = kv.Key.Replace(ffvName, ffi);
                    string address = kv.Value.Replace(ffvName, ffi).Replace(FfvGroup, FfiGroup);
                    var asset = Load(address);
                    Plugin.L.LogInfo($"[MUSIC] {FfvGroup}[{kv.Key}] = {kv.Value} -> {FfiGroup}[{key}] = {address} ({(asset != null ? asset.bytes.Length + " bytes" : "NOT FOUND")})");
                    if (asset == null) continue;
                    if (!group.ContainsKey(key)) group.Add(key, address);
                    if (!rm.completeAssetDic.ContainsKey(address)) rm.completeAssetDic.Add(address, asset);
                    added++;
                }
                var ffvRow = FindRow(bgm, ffvName);
                string ext = ffvRow != null && ffvRow.AssetName.EndsWith(".mab") ? ".mab" : "";
                string line = $"{id},{FfiGroup},SWAV_BGM_{ffi}{ext}";
                bgm[id] = new Last.Data.Master.BgmAsset(line);
                Plugin.L.LogInfo($"[MUSIC] bgm {id} = {line} (FFV's row: {(ffvRow == null ? "none" : ffvRow.Id + "," + ffvRow.BgmName + "," + ffvRow.AssetName)})");
            }
            if (!pm.ContainsKey(FfiGroup)) pm.Add(FfiGroup, group);
            _done = added > 0;
            if (!_done) _failed = true;
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[MUSIC] " + e);
            _failed = true;
            return true;
        }
    }

    private static Last.Data.Master.BgmAsset? FindRow(Il2CppSystem.Collections.Generic.Dictionary<int, Last.Data.Master.BgmAsset> bgm, string name)
    {
        foreach (var kv in bgm)
            if (kv.Value.AssetName != null && kv.Value.AssetName.Contains(name)) return kv.Value;
        return null;
    }

    // The bundle stores "…/SWAV_BGM_FF1_04.win.mab.bytes"; the address may or may not carry ".bytes".
    private static TextAsset? Load(string address)
    {
        foreach (var name in new[] { address, address + ".bytes" })
        {
            var o = _bundle!.LoadAsset(name, Il2CppInterop.Runtime.Il2CppType.Of<TextAsset>());
            if (o != null)
            {
                var t = o.Cast<TextAsset>();
                t.hideFlags = HideFlags.HideAndDontSave;
                return t;
            }
        }
        return null;
    }
}
