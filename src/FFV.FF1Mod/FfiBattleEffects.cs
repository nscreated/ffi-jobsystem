using System;
using System.Collections.Generic;
using System.IO;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI's own animations and sounds for the magic plan's new spells (GameContext). FFV has none of these effects:
//   ff1-cache/battlefx/ef_*.bundle      FFI's effect bundles (depend on FFI's effects meshes / textures, FfiDeps)
//   ff1-cache/battlefx/se_*.bundle      FFI's ff0 / ff1 battle-effect SE bundles
//   ff1-cache/battlefx/manifest.tsv     bundle, path-table key, address of every asset (the extractor; case kept)
// -> a path group per effect (its name) and the SEs added to FFV's groups of the same name; the assets go into
//    ResourceManager.completeAssetDic (as FfiEffect / FfiMusic)
// -> se_asset rows 7101+ and battle_effect_asset rows 7101+ (FFI's position / display types, the new SE)
// -> each new spell's ability uses FFI's effect (Heal / Healara / Healaga / Stona: FFV's own ef_ff0 rows).
// Without the files, or when the game is not FFI, the spells keep the FFV effects tools/magic/gen.py gave them.
internal static class FfiBattleEffects
{
    // spell name (FfiMagicRows.Spells) -> FFI's effect, position type, display type, SE group, SE asset
    private static readonly (string Spell, string Effect, int Pos, int Disp, string SeGroup, string Se)[] Map =
    {
        ("Dia", "ef_ff1_dia", 5, 0, "ff1_battle_effect", "SWAV_ff1_se015_dia"),
        ("Diara", "ef_ff1_diara", 5, 0, "ff1_battle_effect", "SWAV_ff1_se016_diara"),
        ("Diaga", "ef_ff1_diaga", 5, 0, "ff1_battle_effect", "SWAV_ff1_se017_diaga"),
        ("Diaja", "ef_ff1_diaja", 5, 0, "ff1_battle_effect", "SWAV_ff1_se018_diaja"),
        ("Invis", "ef_ff1_invis", 5, 0, "ff1_battle_effect", "SWAV_ff1_se032_invis"),
        ("Invisira", "ef_ff1_invisira", 5, 0, "ff1_battle_effect", "SWAV_ff1_se033_invisira"),
        ("Blindna", "ef_ff1_blindna", 5, 0, "ff1_battle_effect", "SWAV_ff1_se025_blindna"),
        ("Vox", "ef_ff1_vox", 5, 0, "ff1_battle_effect", "SWAV_ff1_se036_vox"),
        ("NulShock", "ef_ff1_nulshock", 5, 0, "ff1_battle_effect", "SWAV_ff1_se028_nulshock"),
        ("NulBlaze", "ef_ff1_nulblaze", 5, 0, "ff1_battle_effect", "SWAV_ff1_se027_nulblaze"),
        ("NulFrost", "ef_ff1_nulfrost", 5, 0, "ff1_battle_effect", "SWAV_ff1_se029_nulfrost"),
        ("NulDeath", "ef_ff1_nuldeath", 5, 0, "ff1_battle_effect", "SWAV_ff1_se030_nuldeath"),
        ("NulAll", "ef_ff1_nulall", 5, 0, "ff1_battle_effect", "SWAV_ff1_se031_nulall"),
        ("Protera", "ef_ff1_protera", 5, 0, "ff1_battle_effect", "SWAV_ff1_se023_protera"),
        ("Focus", "ef_ff1_focus", 5, 0, "ff1_battle_effect", "SWAV_ff1_se060_focus"),
        ("Focara", "ef_ff1_focara", 5, 0, "ff1_battle_effect", "SWAV_ff1_se061_focara"),
        ("Sleepra", "ef_ff1_sleepra", 5, 0, "ff1_battle_effect", "SWAV_ff1_se059_sleepra"),
        ("Slowra", "ef_ff1_slowra", 5, 0, "ff1_battle_effect", "SWAV_ff1_se064_slowra"),
        ("Temper", "ef_ff1_temper", 5, 0, "ff1_battle_effect", "SWAV_ff1_se062_temper"),
        ("Saber", "ef_ff1_saber", 5, 0, "ff1_battle_effect", "SWAV_ff1_se076_saber"),
        ("Dark", "ef_ff0_blind", 5, 0, "ff0_battle_effect", "SWAV_ff0_se077_blind"),
        ("Hold", "ef_ff0_hold", 5, 2, "ff0_battle_effect", "SWAV_ff0_se065_hold"),
        ("Fear", "ef_ff0_fear", 5, 0, "ff0_battle_effect", "SWAV_ff0_se035_fear"),
        ("Scourge", "ef_ff0_scourge", 5, 0, "ff0_battle_effect", "SWAV_ff0_se068_scourge"),
        ("Quake", "ef_ff0_quake", 5, 0, "ff0_battle_effect", "SWAV_ff0_se073_quake"),
        ("Stun", "ef_ff0_stun", 5, 0, "ff0_battle_effect", "SWAV_ff0_se074_stun"),
        ("Kill", "ef_ff0_kill", 5, 0, "ff0_battle_effect", "SWAV_ff0_se085_kill"),
    };
    // FFI draws these with ef_ff0 effects FFV has too
    private static readonly (string Spell, string Effect)[] FfvOwn =
        { ("Heal", "ef_ff0_cure"), ("Healara", "ef_ff0_cura"), ("Healaga", "ef_ff0_curaga"), ("Stona", "ef_ff0_stona") };

    private const int IdBase = 7101;   // battle_effect_asset and se_asset rows (registry)
    private static string Dir => Path.Combine(CacheSprites.CacheRoot, "battlefx");
    private static void L(string s) => Plugin.L.LogInfo("[BATTLEFX] " + s);

    private static bool _done;
    private static readonly List<AssetBundle> _bundles = new();
    private static readonly Dictionary<string, UnityEngine.Object> _assets = new();

    // Call until it returns true (managers and master data ready; FfiMagic's rows in).
    internal static bool Ensure()
    {
        if (_done) { Keep(); return true; }
        if (!GameContext.Ffi || !File.Exists(Path.Combine(Dir, "manifest.tsv"))) return _done = true;
        var rm = ResourceManager.Instance;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
        var mm = MasterManager.Instance;
        var abilities = mm?.GetList<Ability>();
        var effects = mm?.GetList<BattleEffectAsset>();
        var ses = mm?.GetList<SeAsset>();
        if (rm?.completeAssetDic == null || pm == null || abilities == null || effects == null || ses == null
            || effects.Count == 0 || !abilities.ContainsKey(FfiMagicRows.Spells[0].Ability)) return false;
        _done = true;
        try
        {
            if (!FfiDeps.Load()) return true;
            LogTemplate(pm, "ef_ff0_fira"); LogTemplate(pm, "ff1_battle_effect");
            // the manifest: bundle -> (key, address)
            var manifest = new Dictionary<string, List<(string key, string address)>>();
            foreach (var line in File.ReadAllLines(Path.Combine(Dir, "manifest.tsv")))
            {
                var p = line.Split('\t');
                if (p.Length < 3) continue;
                if (!manifest.TryGetValue(p[0], out var l)) manifest[p[0]] = l = new();
                l.Add((p[1], p[2]));
            }
            // SE bundles: only the SEs the spells use
            var seBundles = new Dictionary<string, AssetBundle>();
            foreach (var g in new[] { "ff0_battle_effect", "ff1_battle_effect" })
            {
                var b = Open("se_" + g);
                if (b != null) seBundles[g] = b;
            }
            int id = IdBase, effectsAdded = 0, spells = 0;
            var spellAbility = new Dictionary<string, int>();
            foreach (var s in FfiMagicRows.Spells) spellAbility[s.Name] = s.Ability;
            foreach (var m in Map)
            {
                int rowId = id++;
                // sound
                int seId = 0;
                if (seBundles.TryGetValue(m.SeGroup, out var sb) && manifest.TryGetValue("se_" + m.SeGroup, out var seList))
                    foreach (var (key, address) in seList)
                    {
                        if (!key.StartsWith(m.Se)) continue;
                        var obj = Load(sb, address, Il2CppInterop.Runtime.Il2CppType.Of<TextAsset>());
                        if (obj == null) break;
                        _assets[address] = obj;
                        if (!pm.ContainsKey(m.SeGroup)) pm.Add(m.SeGroup, new Il2CppSystem.Collections.Generic.Dictionary<string, string>());
                        if (!pm[m.SeGroup].ContainsKey(key)) pm[m.SeGroup].Add(key, address);
                        if (!ses.ContainsKey(rowId)) ses.Add(rowId, new SeAsset($"{rowId},{m.SeGroup},{m.Se}.sab,0"));
                        seId = rowId;
                        break;
                    }
                // effect
                var eb = manifest.ContainsKey(m.Effect) ? Open(m.Effect) : null;
                if (eb == null) continue;
                var group = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
                int n = 0;
                foreach (var (key, address) in manifest[m.Effect])
                {
                    var obj = Load(eb, address, Il2CppInterop.Runtime.Il2CppType.Of<UnityEngine.Object>());
                    if (obj == null) continue;
                    _assets[address] = obj;
                    group[key] = address;
                    n++;
                }
                if (n == 0)
                {
                    var names = eb.GetAllAssetNames();
                    L($"{m.Effect}: nothing loaded; {names.Length} names, e.g. {(names.Length > 0 ? names[0] : "-")}; manifest e.g. {manifest[m.Effect][0].address}");
                    continue;
                }
                if (!pm.ContainsKey(m.Effect)) pm.Add(m.Effect, group);
                if (!effects.ContainsKey(rowId)) effects.Add(rowId, new BattleEffectAsset($"{rowId},{m.Effect},{m.Pos},{m.Disp},{seId},0,0"));
                effectsAdded++;
                if (spellAbility.TryGetValue(m.Spell, out int ab) && abilities.ContainsKey(ab)) { abilities[ab].BattleEffectAssetId = rowId; spells++; }
            }
            foreach (var (spell, effect) in FfvOwn)
                foreach (var kv in effects)
                    if (kv.Value.AssetName == effect && spellAbility.TryGetValue(spell, out int ab) && abilities.ContainsKey(ab))
                    { abilities[ab].BattleEffectAssetId = kv.Key; spells++; break; }
            L($"{effectsAdded}/{Map.Length} FFI effects as rows {IdBase}+, {_assets.Count} assets; {spells} spells use FFI's effects");
            Keep();
        }
        catch (Exception e) { Plugin.L.LogError("[BATTLEFX] " + e); }
        return true;
    }

    private static void LogTemplate(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.Dictionary<string, string>> pm, string group)
    {
        if (!pm.ContainsKey(group)) { L($"FFV's path table has no {group}"); return; }
        int i = 0;
        foreach (var kv in pm[group]) { if (i++ >= 3) break; L($"FFV's {group}[{kv.Key}] = {kv.Value}"); }
    }

    private static AssetBundle Open(string name)
    {
        string f = Path.Combine(Dir, name + ".bundle");
        var b = File.Exists(f) ? AssetBundle.LoadFromFile(f) : null;
        if (b == null) { L($"could not open {f}"); return null; }
        _bundles.Add(b);
        return b;
    }

    // the bundle names assets with their extension (case as the bundle gives it: compared without case)
    private static UnityEngine.Object Load(AssetBundle b, string address, Il2CppSystem.Type type)
    {
        string lower = address.ToLowerInvariant() + ".";
        foreach (var n in b.GetAllAssetNames())
        {
            string nl = n.ToLowerInvariant();
            if (!nl.StartsWith(lower) || nl.Substring(lower.Length).Contains('/')) continue;
            var o = b.LoadAsset(n, type);
            if (o != null) { o.hideFlags = HideFlags.DontUnloadUnusedAsset; return o; }
        }
        return null;
    }

    private static void Keep()
    {
        var d = ResourceManager.Instance?.completeAssetDic;
        if (d == null) return;
        foreach (var kv in _assets)
        {
            if (d.ContainsKey(kv.Key))
            {
                if (d[kv.Key] != null && d[kv.Key].Pointer == kv.Value.Pointer) continue;
                d.Remove(kv.Key);
            }
            d.Add(kv.Key, kv.Value);
        }
    }
}
