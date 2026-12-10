using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using Last.Data.Master;
using Last.Management;

namespace FFV.FF1Mod;

// Battle action log for the self-test (on while [AutoTest] Battle > 0): every act FFV starts
// (BattleActExection.SetBattleActData) is logged as
//   [BATTLE] act <actor> #<monster id or 'party'> -> <ability name> (<ability id>)
// and counted, so a test can tell which abilities each monster's AI picked. Log only.
internal static class BattleLog
{
    internal static readonly Dictionary<string, int> Counts = new();
    private static Dictionary<int, string>? _names;

    internal static void Patch()
    {
        try
        {
            var h = new Harmony(Plugin.Guid + ".battlelog");
            var m = AccessTools.Method(typeof(BattleActExection), nameof(BattleActExection.SetBattleActData), new[] { typeof(BattleActData) });
            h.Patch(m, prefix: new HarmonyMethod(typeof(BattleLog), nameof(Prefix)));
            Plugin.L.LogInfo("[BATTLE] act log on");
        }
        catch (Exception e) { Plugin.L.LogError("[BATTLE] could not patch: " + e.Message); }
    }

    private static void Prefix(BattleActData battleActData)
    {
        try
        {
            var u = battleActData?.AttackUnitData;
            string actor = "?";
            if (u != null)
            {
                var e = u.TryCast<BattleEnemyData>();
                actor = e != null ? $"{Msg(e.MonsterMaster?.MesIdName)} #{e.MonsterMaster?.Id}" : "party";
            }
            var list = battleActData?.abilityList;
            var parts = new List<string>();
            if (list != null) foreach (var a in list) if (a != null) parts.Add($"{Name(a.Id)} ({a.Id})");
            string what = parts.Count > 0 ? string.Join(" + ", parts) : "-";
            Plugin.L.LogInfo($"[BATTLE] act {actor} -> {what}");
            string key = $"{actor}: {what}";
            Counts[key] = Counts.TryGetValue(key, out var n) ? n + 1 : 1;
        }
        catch (Exception x) { Plugin.L.LogWarning("[BATTLE] log failed: " + x.Message); }
    }

    private static string Msg(string? key)
    {
        if (string.IsNullOrEmpty(key) || key == "None") return "";
        try { return MessageManager.Instance?.GetMessage(key) ?? key; } catch { return key; }
    }

    private static string Name(int abilityId)
    {
        if (abilityId == 381) return "Attack";       // FFV's monster attack has no name of its own
        if (_names == null)
        {
            _names = new Dictionary<int, string>();
            var c = MasterManager.Instance?.GetList<Content>();
            if (c != null)
                foreach (var kv in c)
                    if (kv.Value.TypeId == 4 && !_names.ContainsKey(kv.Value.TypeValue)) _names[kv.Value.TypeValue] = Msg(kv.Value.MesIdName);
        }
        return _names.TryGetValue(abilityId, out var n) && n != "" ? System.Text.RegularExpressions.Regex.Replace(n, "<[^>]+>", "") : "?";
    }
}
