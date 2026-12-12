using System;
using System.Collections.Generic;
using System.IO;
using Last.Battle;

namespace FFV.FF1Mod;

/// <summary>
/// Blue Magic for FFI's monsters (MASTER-PLAN 4.6, docs/MAGIC.md "Blue Magic"). At the end of a battle FFV
/// (Last.Systems.StatusUpProvider.GetLearningAbility) teaches a character with Learning the abilities of type 504
/// (Blue Magic) that hit a party member, mapped through Serial.FF5.Management.BlueMagicData.BlueMagicLearningAbilityIds
/// (Blue spell -> teaching ability ids). FFV's monsters, and the FFI monsters given an FFV Blue spell, use the
/// spell's own id and need nothing here. FFI's own skills of the same kind (Blaze, Mind Blast, Tsunami ...) teach
/// through type-504 copies (tools/monsters/gen.py), listed in monsters/blue.tsv: those links are added while the
/// game is FFI and taken out otherwise, so FFV's own game learns as before.
/// </summary>
internal static class FfiBlueMagic
{
    private static List<(int Blue, int Teacher)>? _links;
    private static bool _added;
    private static string _owned = "";

    private static void L(string s) => Plugin.L.LogInfo("[BLUE] " + s);

    // each tick: our links in while the game is FFI, out otherwise
    internal static void Sync()
    {
        if (AutoTest.On) TestOwned();
        bool ffi = GameContext.Ffi && FfiMonsters.On;
        if (ffi == _added) return;
        var prov = Serial.ProviderManager.instance?.BlueMagicProvider;
        var dict = prov?.serialData?.TryCast<Serial.FF5.Management.BlueMagicData>()?.BlueMagicLearningAbilityIds;
        if (dict == null || dict.Count == 0) return;
        _links ??= Read();
        int n = 0;
        foreach (var (blue, teacher) in _links)
        {
            if (!dict.ContainsKey(blue)) dict[blue] = new Il2CppSystem.Collections.Generic.List<int>();
            var list = dict[blue];
            if (ffi && !list.Contains(teacher)) { list.Add(teacher); n++; }
            if (!ffi && list.Contains(teacher)) { list.Remove(teacher); n++; }
        }
        _added = ffi;
        L($"{(ffi ? "added" : "removed")} {n} teaching abilities; check {(_links.Count > 0 ? $"{_links[0].Teacher} -> {prov.GetLearningAbilityId(_links[0].Teacher)}" : "none")}");
    }

    private static List<(int, int)> Read()
    {
        var o = new List<(int, int)>();
        string f = Path.Combine(FfiMonsters.Dir, "blue.tsv");
        if (!File.Exists(f)) { L("no blue.tsv (run tools/monsters/gen.py)"); return o; }
        foreach (var line in File.ReadLines(f))
        {
            var p = line.Split('\t');
            if (p.Length == 2 && int.TryParse(p[0], out int b) && int.TryParse(p[1], out int t)) o.Add((b, t));
        }
        return o;
    }

    // ---------- test logs (AutoTest only) ----------

    // the Blue spells the party owns, when that changes
    private static void TestOwned()
    {
        var u = Last.Management.UserDataManager.Instance();
        if (u?.OwnedCharacterList == null) return;
        var sb = new System.Text.StringBuilder();
        foreach (var c in u.OwnedCharacterList)
        {
            if (c?.OwnedAbilityList == null) continue;
            foreach (var a in c.OwnedAbilityList)
                if (a?.Ability != null && a.Ability.AbilityGroupId == 9) sb.Append($" [{c.Id}]{a.Ability.Id}");
        }
        string s = sb.ToString();
        if (s != _owned) { _owned = s; L($"test: Blue spells owned:{(s.Length > 0 ? s : " none")}"); }
    }

    internal static void Patch(HarmonyLib.Harmony h)
    {
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Last.Systems.StatusUpProvider), nameof(Last.Systems.StatusUpProvider.GetLearningAbility)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(FfiBlueMagic), nameof(LearningPost)));
    }

    // FFV's end-of-battle learning check, per character: the non-Attack acts it saw (and whom they hit), what it teaches
    private static void LearningPost(Last.Data.User.OwnedCharacterData target, BattleSkillUpInformation battleLog,
        Il2CppSystem.Collections.Generic.List<int> __result)
    {
        if (!AutoTest.On) return;
        try
        {
            var acts = new List<string>();
            if (battleLog?.BattleActLogDataList != null)
                foreach (var lg in battleLog.BattleActLogDataList)
                {
                    var ad = lg?.BattleActData;
                    if (ad?.abilityList == null) continue;
                    foreach (var ab in ad.abilityList)
                        if (ab != null && ab.Id != 381) acts.Add($"{ab.Id}->{Who(ad.TargetUnitDatas)}");
                }
            var got = new List<string>();
            if (__result != null) foreach (var x in __result) got.Add(x.ToString());
            L($"test: learning check [{target?.Id}] job {target?.JobId}: acts {string.Join(" ", acts)}; learns [{string.Join(",", got)}]");
        }
        catch (Exception e) { L("test: learning log failed: " + e.Message); }
    }

    private static string Who(IEnumerable<BattleUnitData>? l)
    {
        if (l == null) return "-";
        var o = new List<string>();
        foreach (var u in l)
        {
            var p = u?.TryCast<BattlePlayerData>();
            o.Add(p != null ? $"P{p.ownedCharacterData?.Id}" : u?.TryCast<BattleEnemyData>() != null ? "E" : "?");
        }
        return string.Join("+", o);
    }
}
