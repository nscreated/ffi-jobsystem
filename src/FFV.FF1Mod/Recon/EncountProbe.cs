using System.Collections.Generic;
using System.Linq;
using Last.Data.Master;
using Last.Management;
using Last.Map;
using HarmonyLib;

namespace FFV.FF1Mod.Recon;

/// <summary>Test only: how FFV's engine turns a monster set's rates into a party. For each set listed in the
/// file tmp/enc_probe (ids, one line, comma-separated), every draw 0..EncountRondomMax-1 goes through
/// EncountTable.GetFractionNumber / GetEncountData; the log gives each party's share.</summary>
internal static class EncountProbe
{
    private static int _last = -1, _checks;
    private static bool _hurt;
    /// <summary>Test only (file tmp/enc_steps): logs EncounterLot's counter at each step check.</summary>
    internal static void PatchSteps()
    {
        if (!AutoTest.On || !System.IO.File.Exists("/home/jeff/.claude/jobs/92afb078/tmp/enc_steps")) return;
        var h = new Harmony(Plugin.Guid + ".encsteps");
        h.Patch(AccessTools.Method(typeof(EncounterLot), nameof(EncounterLot.CheckEncount)),
            postfix: new HarmonyMethod(typeof(EncountProbe), nameof(After)));
        Plugin.L.LogInfo("[ENCSTEPS] on");
    }
    private static void After(EncounterLot __instance, bool __result)
    {
        int mc = __instance.moveCounter;
        if (mc == _last && !__result) return;
        _last = mc; _checks++;
        var r = __instance.stepsRange;
        Plugin.L.LogInfo($"[ENCSTEPS] check {_checks} move {mc} subtract {__instance.subtractSteps} range {r.Min}-{r.Max} -> {__result}");
    }

    // Test only (file tmp/inn_probe): hurt the party before a RUNSCRIPT inn script (HP 1, MP 0, the second member
    // KO), and log every member's HP / MP / conditions (Party()) before and after.
    internal static bool InnTest => AutoTest.On && System.IO.File.Exists("/home/jeff/.claude/jobs/92afb078/tmp/inn_probe");
    internal static void Hurt()
    {
        if (!InnTest) return;
        if (_hurt) return;
        _hurt = true;
        var h = new Harmony(Plugin.Guid + ".innprobe");
        h.Patch(AccessTools.Method(typeof(Last.Interpreter.Instructions.External.Character), "RecoveryMp"),
            postfix: new HarmonyMethod(typeof(EncountProbe), nameof(AfterMp)));
        int i = 0;
        foreach (var c in Last.Management.UserDataManager.Instance().OwnedCharacterList)
        {
            if (c?.Parameter == null) continue;
            c.Parameter.CurrentMP = 0;
            if (i++ == 1) { c.Parameter.CurrentHP = 0; Last.Interpreter.Instructions.External.Character.AddCondition(c.Id, 5); }
            else c.Parameter.CurrentHP = 1;
        }
        Plugin.L.LogInfo("[INNPROBE] hurt: " + Party());
    }
    private static void AfterMp(int characterId) => Plugin.L.LogInfo($"[INNPROBE] after RecoveryMp({characterId}): " + Party());

    internal static string Party()
    {
        var o = new List<string>();
        foreach (var c in Last.Management.UserDataManager.Instance().OwnedCharacterList)
        {
            if (c?.Parameter == null) continue;
            var cs = new List<string>();
            foreach (var k in c.Parameter.CurrentConditionList) cs.Add(k.Id.ToString());
            o.Add($"{c.Id}: {c.Parameter.CurrentHP}/{c.Parameter.ConfirmedMaxHp()} mp {c.Parameter.CurrentMP}/{c.Parameter.ConfirmedMaxMp()} [{string.Join(",", cs)}]");
        }
        return string.Join("; ", o);
    }

    internal static void Run()
    {
        Hurt();
        Ko();
        RunRest();
    }

    // test only: ENEMYHP for any battle (a scene's too): once per battle, each enemy's HP to that % of max
    private static bool _hpSet;
    internal static void EnemyHp()
    {
        int pct = AutoTest.EnemyHpPercent?.Value ?? 0;
        if (!AutoTest.On || pct <= 0) return;
        var bp = Last.Battle.BattlePlugManager.instance;
        var list = bp?.BattleStatusControl?.BattleStatusControlInfo?.BattleEnemyDatasList;
        if (bp == null || !bp.isBattle || list == null || list.Count == 0) { _hpSet = false; return; }
        if (_hpSet) return;
        _hpSet = true;
        foreach (var e in list)
        {
            var p = e?.BattleUnitDataInfo?.Parameter;
            if (p != null) p.CurrentHP = System.Math.Max(1, p.ConfirmedMaxHp() * pct / 100);
        }
        Plugin.L.LogInfo($"[KOPROBE] battle: {list.Count} enemies at {pct}% HP");
    }

    private static bool _ko;
    internal static void Ko()
    {
        if (_ko) return;
        // test only (file tmp/ko_probe = member indices, e.g. "0,1"): those members start KO (issue #13: the lead)
        const string ko = "/home/jeff/.claude/jobs/92afb078/tmp/ko_probe";
        if (AutoTest.On && System.IO.File.Exists(ko) && Last.Management.UserDataManager.Instance()?.OwnedCharacterList?.Count > 0)
        {
            _ko = true;
            var idx = new HashSet<int>(System.IO.File.ReadAllText(ko).Split(',', System.StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x.Trim())));
            int i = 0;
            foreach (var c in Last.Management.UserDataManager.Instance().OwnedCharacterList)
            {
                if (c?.Parameter != null && idx.Contains(i)) { c.Parameter.CurrentHP = 0; Last.Interpreter.Instructions.External.Character.AddCondition(c.Id, 5); }
                i++;
            }
            Plugin.L.LogInfo("[KOPROBE] " + Party());
        }
    }

    private static void RunRest()
    {
        if (AutoTest.On && System.IO.File.Exists("/home/jeff/.claude/jobs/92afb078/tmp/inn_probe"))
        {
            var C = typeof(Last.Interpreter.Instructions.External.Character);
            foreach (var pr in C.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                if (pr.PropertyType == typeof(int) || pr.PropertyType == typeof(string))
                    Plugin.L.LogInfo($"[INNPROBE] {pr.Name} = {pr.GetValue(null)}");
        }
        const string f = "/home/jeff/.claude/jobs/92afb078/tmp/enc_probe";
        if (!AutoTest.On || !System.IO.File.Exists(f)) return;
        var mm = MasterManager.Instance;
        int max = EncounterLot.EncountRondomMax;
        Plugin.L.LogInfo($"[ENCPROBE] EncountRondomMax {max}");
        foreach (var s in System.IO.File.ReadAllText(f).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            var set = mm.GetData<MonsterSet>(int.Parse(s));
            if (set == null) { Plugin.L.LogInfo($"[ENCPROBE] set {s} missing"); continue; }
            var t = EncountTable.Create(set);
            var fr = new List<string>();
            foreach (var kv in t.fractionDic) fr.Add($"{kv.Key}:{kv.Value}");
            var tally = new Dictionary<int, int>();
            int n = System.Math.Max(max, 1);
            for (int v = 0; v < n; v++)
            {
                int idx = t.GetFractionNumber(v);
                var p = t.GetEncountData(idx);
                int id = p == null ? -1 : p.Id;
                tally[id] = tally.GetValueOrDefault(id) + 1;
            }
            Plugin.L.LogInfo($"[ENCPROBE] set {s} fractions [{string.Join(" ", fr)}] -> " +
                string.Join(" ", tally.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{100.0 * kv.Value / n:0.0}%")));
        }
    }
}
