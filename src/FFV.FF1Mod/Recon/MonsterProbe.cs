using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Recon (FFI monsters), switch [Recon] Monsters = Off | Log. Log only:
//   M1 once the path table exists: AssetBundlePathMatch groups holding FFV's monster sprites (mn_ff5_001) and
//      monster AI scripts (key sc_ai_001_Goblin): group name, key -> address (how a battle finds them by
//      group + asset name).
//   M2 every frame: new ResourceManager.completeAssetDic keys that look like monster assets (Battle/Monster,
//      MonsterAI, Battle/BackGround), with the object type: what a battle loads.
// Never save.
internal sealed class MonsterProbe : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode != null && Mode.Value == "Log";
    private bool _paths;
    private int _lastCount = -1;
    private readonly HashSet<string> _seen = new();

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "Monsters", "Off",
            new ConfigDescription("Log = log how FFV finds monster sprites / AI scripts. Test only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try { IL2CPPChainloader.AddUnityComponent<MonsterProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[MONPROBE] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[MONPROBE] " + s);

    public void Update()
    {
        try
        {
            if (!_paths) Paths();
            var rm = ResourceManager.Instance;
            var d = rm?.completeAssetDic;
            if (d == null || d.Count == _lastCount) return;
            _lastCount = d.Count;
            foreach (var kv in d)
            {
                var k = kv.Key;
                if (k == null || _seen.Contains(k)) continue;
                if (k.IndexOf("Battle/Monster", StringComparison.OrdinalIgnoreCase) < 0 &&
                    k.IndexOf("MonsterAI", StringComparison.OrdinalIgnoreCase) < 0 &&
                    k.IndexOf("Battle/BackGround", StringComparison.OrdinalIgnoreCase) < 0 &&
                    k.IndexOf("mn_ff", StringComparison.OrdinalIgnoreCase) < 0) continue;
                _seen.Add(k);
                L($"M2 asset {k} : {kv.Value?.GetIl2CppType()?.Name}");
            }
        }
        catch (Exception e) { L("error " + e.Message); }
    }

    private void Paths()
    {
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance;
        if (pm?.originalData == null || pm.originalData.Count == 0) return;
        _paths = true;
        int shown = 0;
        foreach (var g in pm.originalData)
        {
            bool mon = g.Key == "mn_ff5_001" || g.Key == "mn_ff5_002";
            bool ai = false;
            foreach (var e in g.Value) if (e.Key.StartsWith("sc_ai_001")) { ai = true; break; }
            if (!mon && !ai) continue;
            L($"M1 group {g.Key}: {g.Value.Count} entries");
            int n = 0;
            foreach (var e in g.Value)
            {
                if (mon || e.Key.StartsWith("sc_ai_00")) L($"M1   {e.Key} -> {e.Value}");
                if (++n > 400) break;
            }
            shown++;
        }
        L($"M1 done ({shown} groups)");
    }
}
