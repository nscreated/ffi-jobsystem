using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Sub-milestone 2, stage A recon: can we add a new character at runtime and give it an FFI sprite?
// [Recon] NewChars = Off | Log. Called by NewGameFlow just before the party is applied (Config or Menu).
//   A1 asset keys: which completeAssetDic keys a battle-sprite load adds (key format, value types).
//   A2 master rows: character_status 7 (clone of Bartz row 1, job 7 Knight), intermediate_growth_curve
//      rows 133-154 and character_asset rows 133-154 for status 7 (Bartz's sprites; job 7 -> bc_ff1_p001).
//   A3 sprite injection: FFI Warrior PNGs from ff1-cache registered under the A1 key format as bc_ff1_p001,
//      then CharSprites.Get(7, 7).
//   A4 watcher: for 180 s after apply, log new completeAssetDic keys under Chara/ (field, battle).
// Test with ff1-party.txt starting "7:7:Probe,...". Never save.
internal sealed class NewCharsProbe : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => Mode != null && Mode.Value == "Log";

    private const int NewStatus = 7, FirstNewRow = 133;
    private const string BartzRow =
        "1,1,1,1,0,1,1,MSG_CHAR_NAME_06,2,0,0,0,0,0,0,0,0,0,0,4,3,1,0,0,1,0,0,0,0,0,0,0,0,1,1,39,31,3,0,0,77,59,213,176,177,0,0,0,1";

    private static HashSet<string> _seen, _seenOps;
    private static float _watchUntil, _next;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "NewChars", "Off",
            new ConfigDescription(
                "Log = before the New Game party is applied, add a test character (status 7, Knight) with an FFI sprite and log what works. Test only; never save.",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try { IL2CPPChainloader.AddUnityComponent<NewCharsProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[NEWC] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[NEWC] " + s);

    private static Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Object> Dic =>
        ResourceManager.Instance?.completeAssetDic;

    private static HashSet<string> Keys()
    {
        var s = new HashSet<string>();
        var d = Dic;
        if (d == null) return s;
        foreach (var kv in d) s.Add(kv.Key);
        return s;
    }

    private static HashSet<string> OpKeys()
    {
        var s = new HashSet<string>();
        var d = ResourceManager.Instance?.loadOperationDic;
        if (d == null) return s;
        foreach (var kv in d) s.Add(kv.Key);
        return s;
    }

    private static string TypeOf(string key)
    {
        try { var v = Dic[key]; return v == null ? "null" : v.GetIl2CppType().FullName; }
        catch (Exception e) { return "err " + e.GetType().Name; }
    }

    internal static void BeforeApply()
    {
        if (!On) return;
        // Rows first, before any sprite request this session (tests the first-use cache theory).
        try { A2(); } catch (Exception e) { L("A2 failed: " + e); }
        try { A3(); } catch (Exception e) { L("A3 failed: " + e); }
        _seen = Keys();
        _seenOps = OpKeys();
        _watchUntil = Time.realtimeSinceStartup + 180f;
        L($"A4 watching asset keys for 180 s (now {_seen.Count})");
    }

    private static List<string> A1()
    {
        var before = Keys();
        L($"A1 completeAssetDic {before.Count} keys before CharSprites.Get(1, 7)");
        var sp = CharSprites.Get(1, 7);
        var added = Keys().Except(before).OrderBy(k => k).ToList();
        L($"A1 sprite {(sp != null ? sp.name + " tex " + sp.texture.width + "x" + sp.texture.height + " rect " + sp.rect + " pivot " + sp.pivot + " ppu " + sp.pixelsPerUnit : "none")}; {added.Count} keys added");
        foreach (var k in added) L($"A1 + {k}  ({TypeOf(k)})");
        if (added.Count == 0)
            foreach (var k in before.Where(k => k.IndexOf("p001_j07", StringComparison.OrdinalIgnoreCase) >= 0).Take(20))
                L($"A1 = {k}  ({TypeOf(k)})");
        return added;
    }

    private static void A2()
    {
        var mm = MasterManager.Instance;
        var cs = mm.GetList<CharacterStatus>();
        var ig = mm.GetList<IntermediateGrowthCurve>();
        var ca = mm.GetList<CharacterAsset>();
        L($"A2 counts: character_status {cs.Count}, intermediate_growth_curve {ig.Count}, character_asset {ca.Count}");

        if (!cs.ContainsKey(NewStatus))
        {
            var parts = BartzRow.Split(',');
            parts[0] = NewStatus.ToString();            // id
            parts[5] = FirstNewRow.ToString();          // growth_curve_group_id -> our job-1 intermediate row
            parts[6] = "7";                             // job_id Knight
            parts[parts.Length - 1] = NewStatus.ToString(); // character_asset_id
            var row = new CharacterStatus(string.Join(",", parts));
            cs.Add(NewStatus, row);
            L($"A2 status {row.Id}: job {row.JobId} gc {row.GrowthCurveGroupId} asset {row.CharacterAssetId} name {row.MesIdName} " +
              $"str {row.Strength} vit {row.Vitality} agi {row.Agility} mag {row.Magic} cmds {row.CommandId1},{row.CommandId2},{row.CommandId3},{row.CommandId4}");
        }
        for (int job = 1; job <= 22; job++)
        {
            int id = FirstNewRow + job - 1;
            if (!ig.ContainsKey(id))
            {
                var src = ig[job];   // Bartz rows 1-22 are (1, job)
                ig.Add(id, new IntermediateGrowthCurve($"{id},{NewStatus},{job},{src.GrowthCurveGroupId},{src.ExpTableGroupId}"));
            }
            if (!ca.ContainsKey(id))
            {
                var src = ca[job];   // Bartz rows 1-22 are (status 1, job)
                string name = job == 7 ? "bc_ff1_p001" : src.AssetName;
                ca.Add(id, new CharacterAsset($"{id},{NewStatus},{job},{src.AssetType},{name},{src.SizeType},{src.FieldCharacterAssetId}"));
            }
        }
        var chk = mm.GetData<CharacterStatus>(NewStatus);
        var chkA = mm.GetData<CharacterAsset>(FirstNewRow + 6);
        L($"A2 GetData status 7: {(chk != null ? "found job " + chk.JobId : "null")}; GetData asset {FirstNewRow + 6}: " +
          $"{(chkA != null ? chkA.AssetName + " status " + chkA.CharacterStatusId + " job " + chkA.JobId : "null")}");
        L($"A2 counts after: {cs.Count}, {ig.Count}, {ca.Count}");
    }

    // Mirror every BC_FF5_P001_J07 key (base, _O, _Z; FFV loads all battle sprites at the title) as
    // BC_FF1_P001 with the FFI Warrior PNG of the same pose.
    private static void A3()
    {
        var a1Keys = Keys().Where(k => k.IndexOf("BC_FF5_P001_J07", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        var dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "ff1-cache", "chara", "ff1", "bc_ff1_p001");
        if (!Directory.Exists(dir)) { L("A3 no cache folder " + dir); return; }
        int n = 0;
        foreach (var key in a1Keys)
        {
            int at = key.IndexOf("bc_ff5_p001_j07", StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            string orig = key.Substring(at, "bc_ff5_p001_j07".Length);
            string repl = orig == orig.ToUpperInvariant() ? "BC_FF1_P001" : "bc_ff1_p001";
            string newKey = key.Substring(0, at) + repl + key.Substring(at + orig.Length);
            string type = TypeOf(key);
            string pose = Path.GetFileNameWithoutExtension(key);
            string png = Path.Combine(dir, pose + ".png");
            if (Dic.ContainsKey(newKey)) continue;
            if (type.EndsWith("Sprite") && File.Exists(png))
            {
                Dic.Add(newKey, MakeSprite(png, pose));
                n++;
            }
            else if (type.EndsWith("Texture2D") && File.Exists(png))
            {
                Dic.Add(newKey, MakeTexture(png, pose));
                n++;
            }
            else L($"A3 skip {key} ({type})");
        }
        L($"A3 registered {n} objects as bc_ff1_p001");
        foreach (var sfx in new[] { "", "_o", "_z" })
        {
            try
            {
                var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance;
                L($"A3 PathMatch {Mirror(pm?.originalData, "bc_ff5_p001_j07" + sfx, "bc_ff1_p001" + sfx)}");
            }
            catch (Exception e) { L("A3 PathMatch failed: " + e.Message); }
            try
            {
                var cl = Last.Data.CharacterAssetLoader.Instance();
                L($"A3 CharacterAssetLoader.SpriteList {Mirror(cl?.SpriteList, "bc_ff5_p001_j07" + sfx, "bc_ff1_p001" + sfx)}");
            }
            catch (Exception e) { L("A3 CharacterAssetLoader failed: " + e.Message); }
        }
        var rm = ResourceManager.Instance;
        // Each lookup step on its own, FFV's group next to ours.
        var cal = Last.Data.CharacterAssetLoader.Instance();
        var pmi = Il2CppSystem.Asset.AssetBundlePathMatch.Instance;
        foreach (var g in new[] { "bc_ff5_p001_j07", "bc_ff1_p001" })
        {
            string r = $"A3 step {g}:";
            try { r += $" PathMatch.IsExist {pmi.IsExist(g, "Default_00")} GetPath {pmi.GetPath(g, "Default_00")};"; } catch (Exception e) { r += " PathMatch err " + e.Message + ";"; }
            try { r += $" Loader.GetContainsAsset {cal.GetContainsAsset(g, "Default_00")};"; } catch (Exception e) { r += " GetContainsAsset err " + e.Message + ";"; }
            try { var o = rm.GetAssetData<Sprite>(g, "Default_00"); r += $" GetAssetData<Sprite>(g, pose) {(o != null ? o.name : "null")};"; } catch (Exception e) { r += " GetAssetData err " + e.Message + ";"; }
            L(r);
        }
        foreach (int id in new[] { 1, 7, 139 })
        {
            try { L($"A3 step GetPlayerAssetKey({id}, Default_00) = {cal.GetPlayerAssetKey(id, "Default_00")}"); }
            catch (Exception e) { L($"A3 step GetPlayerAssetKey({id}) err {e.Message}"); }
        }
        // playerAsset_<id>_<motion> keys: where they live and what they hold.
        var pk = Keys().Where(k => k.StartsWith("playerAsset_", StringComparison.Ordinal)).ToList();
        L($"A3 playerAsset keys in completeAssetDic: {pk.Count}; motionNames {(cal.motionNames == null ? "null" : string.Join(",", cal.motionNames))}");
        foreach (var k in pk.Where(k => k.StartsWith("playerAsset_7_") || k.StartsWith("playerAsset_1_")).OrderBy(k => k).Take(30))
            L($"A3 = {k} ({TypeOf(k)}{(Dic[k] is var o && o != null && o.TryCast<Sprite>() is Sprite s ? " " + s.name + " " + s.texture.name : "")})");
        // Register playerAsset_139_<motion> from the playerAsset_7_ set (same motions), with our sprites.
        int pn = 0;
        foreach (var k in pk.Where(k => k.StartsWith("playerAsset_7_")).ToList())
        {
            string motion = k.Substring("playerAsset_7_".Length);
            string nk = $"playerAsset_{FirstNewRow + 6}_{motion}";
            if (Dic.ContainsKey(nk)) continue;
            var src = Dic[k]?.TryCast<Sprite>();
            if (src == null) { L($"A3 skip {k} ({TypeOf(k)})"); continue; }
            // FFV's sprite name is the pose (e.g. Default_00); fetch ours by the same pose name.
            var ours = rm.GetAssetData<Sprite>("bc_ff1_p001", src.name);
            if (ours == null) { L($"A3 no FFI pose for {k} -> {src.name}"); continue; }
            Dic.Add(nk, ours);
            pn++;
        }
        L($"A3 registered {pn} playerAsset_{FirstNewRow + 6}_* keys");
        // Other key shapes in the asset table.
        var all = Keys();
        L($"A3 keys not under Assets/: {all.Count(k => !k.StartsWith("Assets/"))}; any containing 'playerAsset': {all.Count(k => k.Contains("playerAsset"))}");
        foreach (var k in all.Where(k => !k.StartsWith("Assets/")).Take(25)) L($"A3 key sample: {k} ({TypeOf(k)})");
        try
        {
            var req = cal.spriteRequestList;
            L($"A3 loader spriteRequestList {(req == null ? "null" : req.Count.ToString())}, countRequested {cal.countRequested}, countLoaded {cal.countLoaded}");
            if (req != null) for (int i = 0; i < Math.Min(6, req.Count); i++) L($"A3 request[{i}] = {string.Join(" | ", req[i])}");
        }
        catch (Exception e) { L("A3 loader list err " + e.Message); }
        // Decisive swap: Lenna Knight Default_00 -> FFI Warrior, then ask the controller for (2, 7).
        try
        {
            string lk = "Assets/GameAssets/Serial/Res/Chara/Battle/BC_FF5_P002_J07/Default_00";
            var ffi = MakeSprite(Path.Combine(dir, "Default_00.png"), "FFI_SWAP_Default_00");
            bool had = Dic.ContainsKey(lk);
            if (had) Dic[lk] = ffi;
            var got = CharSprites.Get(2, 7);
            L($"A3 swap test: key present {had}; CharSprites.Get(2, 7) -> {(got != null ? got.name : "none")}");
        }
        catch (Exception e) { L("A3 swap err " + e.Message); }
        foreach (var an in new[] { "bc_ff5_p001_j07", "bc_ff1_p001" })
            L($"A3 {an}: IsLoadAssetCompleted {rm.IsLoadAssetCompleted(an)} CheckLoadAssetCompleted {rm.CheckLoadAssetCompleted(an)} " +
              $"CheckCompleteAsset {rm.CheckCompleteAsset(an)} CheckLoadingAsset {rm.CheckLoadingAsset(an)}");
        try
        {
            var mm = MasterManager.Instance;
            L($"A3 NameProvider before: GetAssetName(7, 7) = '{Last.Data.CharacterAssetNameProvider.GetAssetName(mm, NewStatus, 7)}', (3, 7) = '{Last.Data.CharacterAssetNameProvider.GetAssetName(mm, 3, 7)}'");
            Last.Data.CharacterAssetNameProvider.Reset();
            Last.Data.CharacterAssetNameProvider.SetupAssetNames();
            L($"A3 NameProvider after Reset+Setup: GetAssetName(7, 7) = '{Last.Data.CharacterAssetNameProvider.GetAssetName(mm, NewStatus, 7)}', (3, 7) = '{Last.Data.CharacterAssetNameProvider.GetAssetName(mm, 3, 7)}'");
        }
        catch (Exception e) { L("A3 NameProvider err " + e); }
        try { HookAll(); } catch (Exception e) { L("T hook error " + e); }
        Traced("Galuf Knight (3, 7)", () => CharSprites.Get(3, 7));
        Traced("Probe Knight (7, 7)", () => CharSprites.Get(NewStatus, 7));
    }

    // Copies group `src` of a group -> (asset -> address) table as group `dst`, with the addresses
    // pointing at BC_FF1_P001 instead of BC_FF5_P001_J07. Returns a short report.
    private static string Mirror(Il2CppSystem.Collections.Generic.Dictionary<string,
        Il2CppSystem.Collections.Generic.Dictionary<string, string>> table, string src, string dst)
    {
        if (table == null) return "table null";
        if (!table.ContainsKey(src)) return $"no group {src} ({table.Count} groups)";
        if (table.ContainsKey(dst)) return $"{dst} already there";
        var copy = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
        string sample = null;
        foreach (var kv in table[src])
        {
            string v = kv.Value ?? "";
            v = v.Replace("BC_FF5_P001_J07", "BC_FF1_P001").Replace("bc_ff5_p001_j07", "bc_ff1_p001");
            copy.Add(kv.Key, v);
            sample ??= $"{kv.Key} -> {kv.Value}";
        }
        table.Add(dst, copy);
        return $"{src} ({copy.Count} entries, e.g. {sample}) mirrored as {dst}";
    }

    // ---- Call trace: log every hooked call (args, result) while _tracing is on. ----
    private static bool _tracing, _hooked;
    private static int _traceLines;

    private static void HookAll()
    {
        if (_hooked) return;
        _hooked = true;
        var h = new HarmonyLib.Harmony("com.nscreated.ffv.ff1mod.newchars");
        var types = new[]
        {
            typeof(Il2CppSystem.Asset.AssetBundlePathMatch), typeof(Last.Data.CharacterAssetLoader),
            typeof(ResourceManager), typeof(Misc.MiscAssetDescAccessor),
            typeof(Last.UI.CharacterImageController), typeof(Last.UI.CharacterImageView),
        };
        var skip = new HashSet<string> { "Update", "UpdateLoaderTask", "LoadOperationTask", "UpdateController", "UpdatePartialLoad", "OnDisable", "Finalize" };
        int ok = 0, fail = 0;
        foreach (var t in types)
        {
            foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
                                           System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (m.IsGenericMethodDefinition || m.IsAbstract || m.IsSpecialName || skip.Contains(m.Name)) continue;
                if (m.Name.StartsWith("_") || m.Name.Contains("b__")) continue;
                try
                {
                    h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(NewCharsProbe), nameof(TPre)),
                               postfix: new HarmonyLib.HarmonyMethod(typeof(NewCharsProbe), nameof(TPost)));
                    ok++;
                }
                catch (Exception e) { fail++; L($"T hook failed {t.Name}.{m.Name}: {e.Message}"); }
            }
        }
        L($"T hooked {ok} methods ({fail} failed)");
    }

    private static string Fmt(object o)
    {
        if (o == null) return "null";
        try
        {
            if (o is string s) return "\"" + s + "\"";
            if (o is UnityEngine.Object uo) return $"{uo.GetIl2CppType().Name}({(uo == null ? "destroyed" : uo.name)})";
            if (o is Il2CppSystem.Object io) return io.GetIl2CppType().Name;
            return o.ToString();
        }
        catch { return "?"; }
    }

    private static void TPre(System.Reflection.MethodBase __originalMethod, object[] __args)
    {
        if (!_tracing || _traceLines > 400) return;
        _traceLines++;
        L($"T > {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}({string.Join(", ", (__args ?? Array.Empty<object>()).Select(Fmt))})");
    }

    private static void TPost(System.Reflection.MethodBase __originalMethod, object __result)
    {
        if (!_tracing || _traceLines > 400) return;
        if (__originalMethod is System.Reflection.MethodInfo mi && mi.ReturnType == typeof(void)) return;
        _traceLines++;
        L($"T < {__originalMethod.DeclaringType.Name}.{__originalMethod.Name} = {Fmt(__result)}");
    }

    private static void Traced(string label, Func<Sprite> f)
    {
        L($"T ==== {label} ====");
        _tracing = true;
        Sprite s = null;
        try { s = f(); } finally { _tracing = false; }
        L($"T ==== {label} -> {(s != null ? s.name : "none")} ====");
    }

    private static Texture2D MakeTexture(string png, string name)
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        ImageConversion.LoadImage(tex, File.ReadAllBytes(png));
        tex.filterMode = FilterMode.Point;
        tex.name = name;
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }

    private static Sprite MakeSprite(string png, string name)
    {
        var tex = MakeTexture(png, name);
        var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), 1f);
        sp.name = name;
        sp.hideFlags = HideFlags.HideAndDontSave;
        return sp;
    }

    public void Update()
    {
        if (_seen == null || Time.realtimeSinceStartup > _watchUntil || Time.realtimeSinceStartup < _next) return;
        _next = Time.realtimeSinceStartup + 1f;
        try
        {
            foreach (var k in Keys())
            {
                if (!_seen.Add(k)) continue;
                if (k.IndexOf("Chara", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("mo_ff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("bc_ff", StringComparison.OrdinalIgnoreCase) >= 0)
                    L($"A4 + {k}  ({TypeOf(k)})");
            }
        }
        catch (Exception e) { L("A4 failed: " + e.Message); _seen = null; }
        try
        {
            var ops = OpKeys();
            foreach (var k in ops) if (_seenOps.Add(k)) L($"A4 load op + {k}");
            foreach (var k in _seenOps.ToList()) if (!ops.Contains(k)) { _seenOps.Remove(k); L($"A4 load op - {k}"); }
        }
        catch (Exception e) { L("A4 ops failed: " + e.Message); }
    }
}
