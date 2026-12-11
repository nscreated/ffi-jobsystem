using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Data.Master;
using Last.Data.User;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI job progression (docs/JOB-PROGRESSION-SPEC.md) for the new characters (status 7..11) while the game is FFI.
// [Jobs] Progression = FFI | Off (default FFI).
//   Milestones  Earth (Lich), Bahamut, Fire (Marilith), Water (Kraken), Wind (Tiamat): FFI flag block, story
//               flags ScenarioFlag4 224..228 (saved with the game). Set by FFI's story events later (6.3);
//               tests set them with [AutoTest] Milestones.
//   Released    the six starting jobs; Earth adds the 12 tier-1 jobs, Fire Geomancer and Dancer, Water
//               Freelancer, Wind Mime (FFV's own release list, global). FFV's initial Freelancer is withdrawn
//               until Water. FFV's main menu offers Jobs and Abilities from the start (SpcialFlagData.IsUsableCommand).
//   Lock        per character: a released job is greyed in the job window until that character meets its
//               prerequisites (Prerequisite below).
internal sealed class JobSystem : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => NewCharacters.On && (Mode == null || Mode.Value == "FFI");
    internal static bool Active => On && GameContext.Ffi && FfiGame();

    [Flags] internal enum Milestone { None = 0, Earth = 1, Bahamut = 2, Fire = 4, Water = 8, Wind = 16 }
    private const int FlagBase = 224;   // ScenarioFlag4 bits 224..228 = the five milestones (FFI flag block, MASTER-PLAN 5)

    // FFV job ids
    internal const int Freelancer = 1, Thief = 2, Monk = 3, RedMage = 4, WhiteMage = 5, BlackMage = 6, Knight = 7, Ninja = 8,
        Ranger = 9, Geomancer = 10, Dragoon = 11, Bard = 12, Summoner = 13, Berserker = 14, Samurai = 15, TimeMage = 16,
        Chemist = 17, Dancer = 18, BlueMage = 19, MysticKnight = 20, Beastmaster = 21, Mime = 22;
    internal static readonly int[] Starting = { Knight, Monk, Thief, WhiteMage, BlackMage, RedMage };
    // spec section 2: each starting job's branch (itself + its two Earth-crystal jobs)
    private static readonly Dictionary<int, int[]> Branch = new()
    {
        [Knight] = new[] { Knight, Dragoon, Samurai },
        [Monk] = new[] { Monk, Berserker, Beastmaster },
        [Thief] = new[] { Thief, Ninja, Ranger },
        [WhiteMage] = new[] { WhiteMage, Chemist, Bard },
        [BlackMage] = new[] { BlackMage, TimeMage, Summoner },
        [RedMage] = new[] { RedMage, BlueMage, MysticKnight },
    };
    // Earth-crystal jobs need this many abilities learned in their parent starting job (judgment call: the spec names
    // the parent but no level; 2 of the 3 pre-Bahamut abilities)
    internal const int TierOneAbilities = 2;
    // pre-Bahamut cap: abilities of learning level 1..3 (the spec's "Lv. 1-3" column)
    internal const int CapAbilities = 3;

    internal static void Bind(ConfigFile cfg)
    {
        Mode = cfg.Bind("Jobs", "Progression", "FFI",
            new ConfigDescription("FFI = the job progression of docs/JOB-PROGRESSION-SPEC.md for the new characters (six starting jobs, " +
                                  "crystal unlocks with per-character prerequisites, job level 3 cap before Bahamut, promoted sprites). Off = FFV's.",
                new AcceptableValueList<string>("FFI", "Off")));
        if (!On) return;
        try
        {
            IL2CPPChainloader.AddUnityComponent<JobSystem>();
            Patch(new HarmonyLib.Harmony(Plugin.Guid + ".jobs"));
        }
        catch (Exception e) { Plugin.L.LogError("[JOBS] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[JOBS] " + s);

    // ---------- state ----------

    // an FFI party: any owned character with a new-character status row
    internal static bool FfiGame()
    {
        var list = UserDataManager.Instance()?.OwnedCharacterList;
        if (list == null) return false;
        foreach (var c in list)
            if (c != null && c.characterStatusId >= NewCharacters.FirstStatus && c.characterStatusId <= NewCharacters.LastStatus) return true;
        return false;
    }

    internal static Milestone Milestones()
    {
        var ds = Last.Interpreter.DataStorage.instance;
        if (ds == null) return Milestone.None;
        var m = Milestone.None;
        for (int i = 0; i < 5; i++)
            if (ds.Get(Last.Interpreter.DataStorage.Category.kScenarioFlag4, FlagBase + i) != 0) m |= (Milestone)(1 << i);
        return m;
    }
    internal static bool Has(Milestone m) => (Milestones() & m) == m;

    internal static void SetMilestone(Milestone m, bool on)
    {
        var ds = Last.Interpreter.DataStorage.instance;
        if (ds == null) return;
        for (int i = 0; i < 5; i++)
            if (((int)m & (1 << i)) != 0) ds.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag4, FlagBase + i, on ? 1 : 0);
        L($"milestone {m} = {on} -> {Milestones()}");
    }

    // ABP thresholds (exp_table type 101, group = job): level n reached at TotalExp
    private static int Threshold(int job, int lv)
    {
        var et = MasterManager.Instance?.GetList<ExpTable>();
        if (et == null) return int.MaxValue;
        foreach (var kv in et)
            if (kv.Value.TypeId == 101 && kv.Value.GroupId == job && kv.Value.Lv == lv) return kv.Value.TotalExp;
        return int.MaxValue;
    }
    private static int MaxLevel(int job)
    {
        int max = 0;
        var lr = MasterManager.Instance?.GetList<Learning>();
        if (lr != null) foreach (var kv in lr) if (kv.Value.JobId == job && kv.Value.Value1 > max) max = kv.Value.Value1;
        return max;
    }

    internal static OwnedJobData? JobData(OwnedCharacterData c, int job)
    {
        var l = c?.OwnedJobDataList;
        if (l == null) return null;
        foreach (var j in l) if (j != null && j.Id == job) return j;
        return null;
    }

    // abilities learned in a job (FFV's OwnedJobData.Level counts from 1 = none learned; see RECENT-FINDINGS)
    internal static int Learned(OwnedCharacterData c, int job)
    {
        var j = JobData(c, job);
        return j == null ? 0 : Math.Max(0, j.Level - 1);
    }
    internal static bool Mastered(OwnedCharacterData c, int job) => Learned(c, job) >= MaxLevel(job) && MaxLevel(job) > 0;

    // ---------- prerequisites (spec section 2) ----------

    internal static readonly int[] EarthJobs = { Dragoon, Samurai, Berserker, Beastmaster, Ninja, Ranger, Chemist, Bard, TimeMage, Summoner, BlueMage, MysticKnight };

    internal static bool Released(Milestone m, int job)
    {
        if (Array.IndexOf(Starting, job) >= 0) return true;
        if (Array.IndexOf(EarthJobs, job) >= 0) return (m & Milestone.Earth) != 0;
        if (job == Geomancer || job == Dancer) return (m & Milestone.Fire) != 0;
        if (job == Freelancer) return (m & Milestone.Water) != 0;
        if (job == Mime) return (m & Milestone.Wind) != 0;
        return false;
    }

    // why the character cannot take the job yet (null = allowed)
    internal static string? Prerequisite(OwnedCharacterData c, int job)
    {
        var m = Milestones();
        if (!Released(m, job)) return "not unlocked";
        if (Array.IndexOf(Starting, job) >= 0) return null;
        foreach (var kv in Branch)
            if (kv.Value[1] == job || kv.Value[2] == job)
                return Learned(c, kv.Key) >= TierOneAbilities ? null : $"{JobName(kv.Key)}: {TierOneAbilities} abilities";
        if (job == Geomancer)
            return Learned(c, BlackMage) >= 3 && (Learned(c, Monk) >= 3 || Learned(c, Ranger) >= 3) ? null : "Black Mage 3 + Monk or Ranger 3";
        if (job == Dancer)
            return Learned(c, Thief) >= 3 && Learned(c, Bard) >= 3 ? null : "Thief 3 + Bard 3";
        int branches = 0;
        foreach (var kv in Branch)
        {
            foreach (var j in kv.Value) if (Mastered(c, j)) { branches++; break; }
        }
        if (job == Freelancer) return branches >= 3 ? null : "a mastered job in 3 branches";
        if (job == Mime) return branches >= 6 ? null : "a mastered job in all 6 branches";
        return null;
    }

    private static string JobName(int job)
    {
        try
        {
            var j = MasterManager.Instance.GetData<Job>(job);
            return MessageManager.Instance.GetMessage(j.MesIdName);
        }
        catch { return "job " + job; }
    }

    // ---------- per-frame upkeep ----------

    private float _next;
    private bool _testDone;
    private string _last = "";
    public void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        try
        {
            if (!GameContext.Ffi || !FfiGame()) return;
            var u = UserDataManager.Instance();
            if (u == null || Last.Interpreter.DataStorage.instance == null) return;
            var bp = Last.Battle.BattlePlugManager.instance;
            if (bp != null && bp.isBattle) return;
            if (!_testDone && AutoTest.On && UnityEngine.Object.FindObjectOfType<FieldMap>() != null) { _testDone = true; TestSetup(u); }
            Upkeep(u);
        }
        catch (Exception e) { Plugin.L.LogWarning("[JOBS] " + e); _next = Time.unscaledTime + 10f; }
    }

    private static void Upkeep(UserDataManager u)
    {

        var m = Milestones();
        var have = new HashSet<int>();
        if (u.ReleasedJobs != null) foreach (var j in u.ReleasedJobs) have.Add(j.Id);
        var uc = new UserDataClient();
        var cc = new OwnedCharacterClient();
        for (int job = 1; job <= 22; job++)
        {
            bool want = Released(m, job);
            if (want && !have.Contains(job))
            {
                uc.AddReleaseJob(job);
                foreach (var c in u.OwnedCharacterList)
                    if (c != null && JobData(c, job) == null) cc.ReleaseJob(c.Id, job);
                L($"released {job} {JobName(job)}");
            }
            else if (!want && have.Contains(job) && !InUse(u, job))
            {
                uc.RemoveReleaseJob(job);
                L($"withdrawn {job} {JobName(job)}");
            }
        }
        string s = $"milestones {m}; released {string.Join(" ", Ids(u))}";
        if (s != _lastState) { _lastState = s; L(s); LogJobs(u); }
    }
    private static string _lastState = "";

    private static bool InUse(UserDataManager u, int job)
    {
        foreach (var c in u.OwnedCharacterList) if (c != null && c.JobId == job) return true;
        return false;
    }
    private static List<int> Ids(UserDataManager u)
    {
        var l = new List<int>();
        if (u.ReleasedJobs != null) foreach (var j in u.ReleasedJobs) l.Add(j.Id);
        return l;
    }

    internal static void LogJobs(UserDataManager u)
    {
        foreach (var c in u.OwnedCharacterList)
        {
            if (c == null || c.characterStatusId < NewCharacters.FirstStatus) continue;
            var sb = new System.Text.StringBuilder($"[{c.Id}] s{c.characterStatusId} job {c.JobId}:");
            if (c.OwnedJobDataList != null)
                foreach (var j in c.OwnedJobDataList) sb.Append($" {j.Id}:L{j.Level}/{j.CurrentProficiency}");
            L(sb.ToString());
        }
    }

    // [AutoTest] Milestones / JobLevels (tests only; tests never save)
    private static void TestSetup(UserDataManager u)
    {
        var ms = AutoTest.Milestones?.Value ?? "";
        foreach (var name in ms.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Enum.TryParse<Milestone>(name, true, out var m)) SetMilestone(m, true);
        var jl = AutoTest.JobLevels?.Value ?? "";
        foreach (var pair in jl.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = pair.Split(':');
            if (p.Length != 2 || !int.TryParse(p[0], out int job) || !int.TryParse(p[1], out int n)) continue;
            foreach (var c in u.OwnedCharacterList)
            {
                if (c == null || c.characterStatusId < NewCharacters.FirstStatus) continue;
                var j = JobData(c, job);
                if (j == null) { new OwnedCharacterClient().ReleaseJob(c.Id, job); j = JobData(c, job); }
                if (j == null) continue;
                j.Level = n + 1;
                j.CurrentProficiency = n > 0 ? Threshold(job, n) : 0;
            }
            L($"test: every FFI character has {n} abilities in job {job}");
        }
        if (jl.Length > 0) LogJobs(u);
    }

    // ---------- job window lock ----------

    private static void Patch(HarmonyLib.Harmony h)
    {
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.Management.SpcialFlagData), nameof(Serial.FF5.Management.SpcialFlagData.IsUsableCommand)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(JobSystem), nameof(UsablePost)));
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.UI.KeyInput.JobContentController), nameof(Serial.FF5.UI.KeyInput.JobContentController.SetData)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(JobSystem), nameof(SetDataPost)));
    }

    // FFV greys Jobs and Abilities until its story releases jobs; FFI's party has them from the start
    private static void UsablePost(Last.Defaine.MenuCommandId id, ref bool __result)
    {
        if (__result) return;
        try
        {
            if ((id == Last.Defaine.MenuCommandId.Job || id == Last.Defaine.MenuCommandId.Ability) && Active) __result = true;
        }
        catch { }
    }

    private static void SetDataPost(Serial.FF5.UI.KeyInput.JobContentController __instance, int characterStatusId, int jobId)
    {
        try
        {
            if (!Active) return;
            var c = ByStatus(characterStatusId);
            if (c == null) return;
            string? why = Prerequisite(c, jobId);
            Dim(__instance, why != null);
            if (why == null) return;
            __instance.SetEnableView(false);
            if (_logged.Add($"{characterStatusId}:{jobId}")) L($"job window: s{characterStatusId} {JobName(jobId)} locked ({why})");
        }
        catch (Exception e) { Plugin.L.LogWarning("[JOBS] SetData: " + e.Message); }
    }

    private static readonly HashSet<string> _logged = new();
    // locked entries drawn dim: name and sprite (entries are reused, so unlocked ones get their colours back)
    private static readonly Dictionary<IntPtr, Color> _colors = new();
    private static void Dim(Serial.FF5.UI.KeyInput.JobContentController content, bool dim)
    {
        foreach (var g in content.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
        {
            if (g == null) continue;
            var n = g.gameObject.name.ToLowerInvariant();
            if (n.Contains("cursor") || n.Contains("master")) continue;
            if (!_colors.TryGetValue(g.Pointer, out var orig)) { orig = g.color; _colors[g.Pointer] = orig; }
            g.color = dim ? new Color(orig.r * 0.4f, orig.g * 0.4f, orig.b * 0.45f, orig.a) : orig;
        }
    }

    private static OwnedCharacterData? ByStatus(int status)
    {
        var list = UserDataManager.Instance()?.OwnedCharacterList;
        if (list == null) return null;
        foreach (var c in list) if (c != null && c.characterStatusId == status) return c;
        return null;
    }
}
