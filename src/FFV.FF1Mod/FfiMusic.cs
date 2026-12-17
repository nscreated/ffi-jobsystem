using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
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
// Tracks: world map 1070, battle 1077 ([Music] Battle = FFI: FFI's monster parties play FFI's battle theme),
// menu 1075 ([Music] Menu = FFI: FFI plays it while the main menu is open; FFV's engine has the same code,
// FieldMap.HaveMenuBgm, driven by game_constant_int BGM_MENU_OPEN, which FFV lacks: added as row 1212),
// opening 1018 (FFI's opening, sc_e_0001; Opening.cs),
// victory 1078 ([Music] Victory = FFI: FFV's fanfare, bgm 7, is swapped for it when FFI monsters are fought).
internal static class FfiMusic
{
    private const string FfvGroup = "ff5_bgm", FfiGroup = "ff1_bgm";

    // FFI world map: FFI bgm 70 = SWAV_BGM_FF1_04 (stands in for FFV's SWAV_BGM_FF5_03, bgm 2)
    internal const int WorldBgm = 1070, BattleBgm = 1077, MenuBgm = 1075, OpeningBgm = 1018, VictoryBgm = 1078;
    // FFI bgm id -> ours (1000 + id); the FFV track is only the template for the path-table entries
    private static readonly (int id, string ffi, string ffv)[] Tracks =
    {
        (WorldBgm, "FF1_04", "FF5_03"), (BattleBgm, "FF1_16", "FF5_03"), (MenuBgm, "FF1_12", "FF5_03"), (OpeningBgm, "FF1_34", "FF5_03"),
        (VictoryBgm, "FF1_17", "FF5_03"),
        // boss themes, as FFI's parties name them: 1015 Garland / Astos / Vampire, 1082 Lich / Kraken,
        // 1016 Marilith / Tiamat, 1017 Chaos
        (1015, "FF1_30", "FF5_03"), (1082, "FF1_31", "FF5_03"), (1016, "FF1_32", "FF5_03"), (1017, "FF1_33", "FF5_03"),
        // vehicles (FFI's transportation rows): ship 4, airship 76 (FfiVehicles)
        (1004, "FF1_09", "FF5_03"), (1076, "FF1_13", "FF5_03"),
    };
    internal static ConfigEntry<string> Battle, Menu, Victory;
    internal static bool FfiBattle => GameContext.Ffi && (Battle == null || Battle.Value == "FFI");
    private static bool FfiMenu => GameContext.Ffi && (Menu == null || Menu.Value == "FFI");
    private static bool FfiVictory => GameContext.Ffi && Victory?.Value != "FFV";
    internal const int FfvBattleBgm = 6, FfvBossBgm = 18, FfvVictoryBgm = 7, MenuConstantRow = 1212;

    internal static void Bind(ConfigFile cfg)
    {
        Battle = cfg.Bind("Music", "Battle", "FFI",
            new ConfigDescription("FFI = FFI's monster parties play FFI's battle theme. FFV = FFV's battle theme.", new AcceptableValueList<string>("FFI", "FFV")));
        Menu = cfg.Bind("Music", "Menu", "FFI",
            new ConfigDescription("FFI = FFI's menu theme plays while the main menu is open, as in FFI. Off = the field music keeps playing (FFV).", new AcceptableValueList<string>("FFI", "Off")));
        Victory = cfg.Bind("Music", "Victory", "FFI",
            new ConfigDescription("FFI = winning against FFI's monster parties plays FFI's victory fanfare. FFV = FFV's fanfare.", new AcceptableValueList<string>("FFI", "FFV")));
    }

    // Victory: FFV's battle plays its fanfare (bgm 7) without reading BGM_BATTLE_WIN again (changing that row
    // did nothing), so the swap happens where every track starts: AudioManager.Play(BGM, 7) becomes 1078 while
    // the battle's enemies are FFI monsters (1000+).
    internal static void PatchVictory(HarmonyLib.Harmony h)
    {
        try
        {
            h.Patch(HarmonyLib.AccessTools.Method(typeof(Last.Management.AudioManager), nameof(Last.Management.AudioManager.Play)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(FfiMusic), nameof(PlayPre)));
        }
        catch (Exception e) { Plugin.L.LogError("[MUSIC] victory hook failed: " + e.Message); }
    }

    private static void PlayPre(Last.Management.AudioType type, ref int id)
    {
        if (type != Last.Management.AudioType.BGM || id != FfvVictoryBgm || !_done || !FfiVictory) return;
        try
        {
            if (!FfiBattleNow()) return;
            id = VictoryBgm;
            Plugin.L.LogInfo($"[MUSIC] victory: bgm {FfvVictoryBgm} -> {VictoryBgm}");
        }
        catch (Exception e) { Plugin.L.LogWarning("[MUSIC] victory: " + e.Message); }
    }

    // an FFI monster (1000+) among the battle's enemies (BattlePlugManager.MonsterParty stays null)
    private static bool FfiBattleNow()
    {
        var bp = Last.Battle.BattlePlugManager.instance;
        if (bp == null || !bp.isBattle) return false;
        var list = bp.BattleStatusControl?.BattleStatusControlInfo?.BattleEnemyDatasList;
        if (list == null) return false;
        foreach (var e in list)
            if ((e?.MonsterMaster?.Id ?? 0) >= 1000) return true;
        return false;
    }

    // logs whenever the playing tracks change ([Recon] Scripts = Log); called from WorldMap's tick
    private static string _last = "";
    private static float _next;
    internal static void Watch()
    {
        if (ScriptProbe.Mode?.Value != "Log" || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.25f;
        try
        {
            var am = AudioManager.Instance;
            if (am == null) return;
            string now = $"{am.GetPlayingBgmId(BgmChannel.Primary)}/{am.GetPlayingBgmId(BgmChannel.Secondary)}";
            if (now == _last) return;
            _last = now;
            Plugin.L.LogInfo($"[MUSIC] now {Playing()}");
        }
        catch { }
    }

    // what plays now, for logs: "bgm <primary>/<secondary>"
    internal static string Playing()
    {
        try
        {
            var am = AudioManager.Instance;
            if (am == null) return "bgm ?";
            var sb = new System.Text.StringBuilder($"bgm {am.GetPlayingBgmId(BgmChannel.Primary)}/{am.GetPlayingBgmId(BgmChannel.Secondary)}");
            var ch = am.bgmChannel?.channels;
            if (ch != null)
                for (int i = 0; i < ch.Length; i++)
                {
                    var p = ch[i];
                    if (p == null) continue;
                    var a = p.asset;
                    sb.Append($" [{i}] {a?.masterId} {a?.assetName}{(p.IsPaused() ? " paused" : "")}{(p.IsFinished() ? " finished" : "")}");
                    try
                    {
                        var pi = p.TryCast<Last.Management.Audio.PlayInstance>();
                        if (pi != null) sb.Append($" {pi.state} t {pi.GetElapsedTime():F1}/{pi.GetPlayLength():F1}{(pi.sead == null ? " no sead" : "")}{(pi.isRequestSuspend ? " suspend" : "")}");
                    }
                    catch { }
                }
            return sb.ToString();
        }
        catch (Exception e) { return "bgm ?" + e.Message; }
    }

    // monster_party rows from ff1-cache carry FFI's own track as 1000 + FFI's bgm id (battle 1077, bosses 1015 / 1016 /
    // 1017 / 1082); without FFI battle music, FFV's battle theme (6) or boss theme (18) instead
    internal static string PartyRow(string line)
    {
        var p = line.Split(',');
        if (p.Length < 3 || !int.TryParse(p[2], out int bgm) || bgm <= 1000) return line;
        if (FfiBattle && File.Exists(Path.Combine(CacheSprites.CacheRoot, "audio", FfiGroup + ".bundle"))) return line;
        p[2] = (bgm == BattleBgm ? FfvBattleBgm : FfvBossBgm).ToString();
        return string.Join(",", p);
    }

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
            // plus the tracks FFI's towns and dungeons play (FfiMapRows, tools/maps/gen.py)
            var all = Tracks.Concat(FfiMapRows.Bgms.Where(b => !Tracks.Any(t => t.id == b.Id)).Select(b => (b.Id, b.Track, "FF5_03")));
            foreach (var (id, ffi, ffvName) in all)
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
                    _ours[address] = asset;
                    added++;
                }
                var ffvRow = FindRow(bgm, ffvName);
                string ext = ffvRow != null && ffvRow.AssetName.EndsWith(".mab") ? ".mab" : "";
                string line = $"{id},{FfiGroup},SWAV_BGM_{ffi}{ext}";
                bgm[id] = new Last.Data.Master.BgmAsset(line);
                Plugin.L.LogInfo($"[MUSIC] bgm {id} = {line} (FFV's row: {(ffvRow == null ? "none" : ffvRow.Id + "," + ffvRow.BgmName + "," + ffvRow.AssetName)})");
            }
            if (!pm.ContainsKey(FfiGroup)) pm.Add(FfiGroup, group);
            if (FfiMenu)
            {
                var gc = Last.Data.Master.MasterManager.Instance.GetList<Last.Data.Master.GameConstantInt>();
                if (gc != null && !gc.ContainsKey(MenuConstantRow))
                {
                    gc.Add(MenuConstantRow, new Last.Data.Master.GameConstantInt($"{MenuConstantRow},BGM_MENU_OPEN,{MenuBgm},0"));
                    Plugin.L.LogInfo($"[MUSIC] game_constant_int {MenuConstantRow}: BGM_MENU_OPEN = {MenuBgm}");
                }
            }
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

    // FFV's audio keeps only a few tracks loaded (AssetInstance.cacheOrder, kCacheNum) and drops the oldest from
    // ResourceManager.completeAssetDic. Its own tracks load again from their bundles; ours are in no bundle FFV knows,
    // so a dropped one stayed silent for the rest of the session (issue #8: shops, the ship, towns). Every tick a
    // dropped track is opened again from FFI's bundle and put back.
    private static readonly Dictionary<string, TextAsset> _ours = new();
    private static readonly HashSet<string> _dropLogged = new();
    internal static void Keep()
    {
        if (!_done || _bundle == null) return;
        var dic = ResourceManager.Instance?.completeAssetDic;
        if (dic == null) return;
        List<string>? lost = null;
        foreach (var kv in _ours)
            if (kv.Value == null || !dic.ContainsKey(kv.Key) || dic[kv.Key] == null) (lost ??= new()).Add(kv.Key);
        if (lost == null) return;
        bool keep = !AutoTest.On || AutoTest.BgmKeep == null || AutoTest.BgmKeep.Value;
        foreach (var address in lost)
        {
            if (_dropLogged.Add(address)) Plugin.L.LogInfo($"[MUSIC] FFV dropped {address.Substring(address.LastIndexOf('/') + 1)}{(keep ? ": put back (each time; logged once)" : " (left dropped: test)")}");
            if (!keep) continue;
            var asset = Load(address);
            if (asset == null) continue;
            _ours[address] = asset;
            if (dic.ContainsKey(address)) dic[address] = asset; else dic.Add(address, asset);
        }
    }

    // test only (AutoTest BgmTour = "1073,1074,..."): each track in turn through FFV's own load and play calls, 4 s each
    private static int _tour = -1;
    private static float _tourAt;
    private static bool _tourPlayed;
    internal static bool TourDone { get; private set; }
    internal static void TourTick()
    {
        string list = AutoTest.BgmTour?.Value ?? "";
        if (TourDone || list.Length == 0) return;
        var fc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
        var am = AudioManager.Instance;
        if (fc == null || am == null) return;
        var ids = list.Split(',').Select(int.Parse).ToArray();
        float t = Time.unscaledTime;
        if (_tour >= 0)
        {
            if (!_tourPlayed && am.AssetIsReady(Last.Management.AudioType.BGM, ids[_tour])) { _tourPlayed = true; fc.PlayBgm(ids[_tour], false); }
            if (t - _tourAt < 4f) return;
            Plugin.L.LogInfo($"[MUSIC] tour {_tour + 1}/{ids.Length}: {ids[_tour]} {(_tourPlayed ? "loaded" : "NEVER LOADED")}; {Playing()}; cache {Last.Management.Audio.AssetInstance.cacheOrder?.Count} of {Last.Management.Audio.AssetInstance.kCacheNum}");
        }
        if (++_tour >= ids.Length) { TourDone = true; Plugin.L.LogInfo("[MUSIC] tour done"); return; }
        _tourAt = t; _tourPlayed = false;
        if (!am.AssetIsReady(Last.Management.AudioType.BGM, ids[_tour])) am.RequestLoadBGMAsset(ids[_tour]);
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
