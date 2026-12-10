using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Recon (FFI world map), switch [Recon] WorldMap = Off | Log. Log only:
//   W1 at start: can a TextAsset be built from a string (needed to swap map JSON in memory)?
//   W2 every frame: new ResourceManager.completeAssetDic keys under Map_10010 / map_far_world, with type,
//      frame and the map-path table (AssetBundlePathMatch) group entries the first time a group shows up;
//      also loadOperationDic keys for those groups (start of a load).
//   W3 when the field map exists: log frame, so the order "assets arrive -> map built" is visible.
// Never save.
internal sealed class WorldMapProbe : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode != null && Mode.Value == "Log";
    private int _lastCount = -1, _lastOps = -1;
    private readonly HashSet<string> _seen = new(), _seenOps = new(), _groups = new();
    private bool _tested, _mapSeen;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "WorldMap", "Off",
            new ConfigDescription("Log = log how FFV loads the world map assets (map_10010). Test only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try { IL2CPPChainloader.AddUnityComponent<WorldMapProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[WMAP] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo($"[WMAP f{Time.frameCount}] " + s);

    private static bool Wanted(string k) =>
        k.IndexOf("Map_10010", StringComparison.OrdinalIgnoreCase) >= 0 ||
        k.IndexOf("map_far_world", StringComparison.OrdinalIgnoreCase) >= 0;

    public void Update()
    {
        try
        {
            if (!_tested)
            {
                _tested = true;
                try
                {
                    var t = new TextAsset("{\"probe\":1}");
                    L($"W1 new TextAsset(string): text '{t.text}', bytes {t.bytes?.Length ?? -1}");
                }
                catch (Exception e) { L("W1 TextAsset(string) failed: " + e.Message); }
            }
            var rm = ResourceManager.Instance;
            var dic = rm?.completeAssetDic;
            if (dic != null && dic.Count != _lastCount)
            {
                _lastCount = dic.Count;
                foreach (var kv in dic)
                {
                    if (!Wanted(kv.Key) || !_seen.Add(kv.Key)) continue;
                    string type = kv.Value == null ? "null" : kv.Value.GetIl2CppType().Name;
                    string extra = "";
                    var ta = kv.Value?.TryCast<TextAsset>();
                    if (ta != null) extra = $" ({ta.text?.Length ?? -1} chars)";
                    var tx = kv.Value?.TryCast<Texture2D>();
                    if (tx != null) extra = $" ({tx.width}x{tx.height})";
                    L($"W2 + {kv.Key}  {type}{extra}");
                    Groups();
                }
            }
            var ops = rm?.loadOperationDic;
            if (ops != null && ops.Count != _lastOps)
            {
                _lastOps = ops.Count;
                foreach (var kv in ops)
                    if (Wanted(kv.Key) && _seenOps.Add(kv.Key)) L($"W2 load op {kv.Key}");
            }
            if (!_mapSeen && UnityEngine.Object.FindObjectOfType<FieldMap>() != null)
            {
                _mapSeen = true;
                L("W3 FieldMap exists");
            }
        }
        catch (Exception e) { L("error " + e.Message); }
    }

    private void Groups()
    {
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
        if (pm == null) return;
        foreach (var g in new[] { "map_10010", "map_far_world" })
        {
            if (_groups.Contains(g) || !pm.ContainsKey(g)) continue;
            _groups.Add(g);
            var items = new List<string>();
            foreach (var kv in pm[g]) items.Add($"{kv.Key} -> {kv.Value}");
            L($"W2 path table '{g}' ({items.Count}): {string.Join(" | ", items.Take(40))}");
        }
    }
}
