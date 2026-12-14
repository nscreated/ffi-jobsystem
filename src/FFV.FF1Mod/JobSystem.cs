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
//               flags ScenarioFlag3 224..228 (saved with the game; FfiFlags; ScenarioFlag4 224..228 before 2026-12-12, moved by Upkeep). Set by FFI's story events later (6.3);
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
    private const int FlagBase = FfiFlags.Milestones;   // ScenarioFlag3 224..228 = the five milestones (FFI flag block, FfiFlags)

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
    // Pre-Bahamut cap per job: the abilities of the spec's "Pre-Bahamut" column, as a prefix of FFV's learning order.
    // The spec's global rule says Lv. 3, but its job table differs per job (White Mage Lv. 1-4, Red Mage Lv. 1-2,
    // Mystic Knight 5, Berserker 1, ...); the table is the more specific, so it wins. Summoner's Call (FFV's 6th) and
    // Geomancer's Find Pits (3rd, after Light Step) cannot come first without reordering FFV's rows: those two
    // follow FFV's order (Summoner 3, Geomancer 1).
    internal const int CapAbilities = 3;   // default, and the level the hybrid prerequisites name
    private static readonly Dictionary<int, int> CapByJob = new()
    {
        [Knight] = 3, [Monk] = 3, [Thief] = 4, [WhiteMage] = 4, [BlackMage] = 4, [RedMage] = 2,
        [Dragoon] = 2, [Samurai] = 3, [Berserker] = 1, [Beastmaster] = 3, [Ninja] = 3, [Ranger] = 3,
        [Chemist] = 3, [Bard] = 2, [TimeMage] = 4, [Summoner] = 3, [BlueMage] = 3, [MysticKnight] = 5,
        [Geomancer] = 1, [Dancer] = 2,
    };
    internal static int CapFor(int job) => CapByJob.TryGetValue(job, out var n) ? n : CapAbilities;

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
            if (ds.Get(Last.Interpreter.DataStorage.Category.kScenarioFlag3, FlagBase + i) != 0) m |= (Milestone)(1 << i);
        return m;
    }
    internal static bool Has(Milestone m) => (Milestones() & m) == m;

    internal static void SetMilestone(Milestone m, bool on)
    {
        var ds = Last.Interpreter.DataStorage.instance;
        if (ds == null) return;
        for (int i = 0; i < 5; i++)
            if (((int)m & (1 << i)) != 0) ds.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag3, FlagBase + i, on ? 1 : 0);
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

    // abilities learned in a job (FFV's OwnedJobData.Level counts from 1 = none learned; see ENGINE-NOTES section 6)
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
            if (!GameContext.Ffi) return;
            KnightWhite();   // as early as the master data exists (FFV caches the job tables)
            NewCharacters.Boot();   // the new characters' rows from boot: a save loaded at the title needs them
            if (!FfiGame()) return;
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
        // milestones saved before 2026-12-12 sat in ScenarioFlag4 224..228, bits FFV's own scripts use: move them
        // (an FFI game only, where FFV's scripts never run)
        var ds = Last.Interpreter.DataStorage.instance;
        if (ds != null && GameContext.Ffi)
            for (int i = 0; i < 5; i++)
                if (ds.Get(Last.Interpreter.DataStorage.Category.kScenarioFlag4, 224 + i) != 0)
                {
                    ds.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag3, FlagBase + i, 1);
                    ds.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag4, 224 + i, 0);
                    L($"milestone {(Milestone)(1 << i)} moved to ScenarioFlag3 {FlagBase + i}");
                }
        CapAll(u);
        NewCharacters.Promote(Has(Milestone.Bahamut));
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
            var ad = c.AbilityDictionary;
            if (ad != null)
            {
                sb.Append("; abilities");
                foreach (var kv in ad) if (kv.Value != null) foreach (var ab in kv.Value) sb.Append(' ').Append(ab?.Content?.Id);
            }
            if (c.LearningAbilitys != null)
            {
                sb.Append("; learned");
                foreach (var id in c.LearningAbilitys) sb.Append(' ').Append(id);
            }
            if (c.OwnedAbilityList != null) sb.Append($"; owned {c.OwnedAbilityList.Count}");
            if (c.CommandList != null)
            {
                sb.Append("; commands");
                foreach (var cmd in c.CommandList) sb.Append(' ').Append(cmd?.Id);
            }
            L(sb.ToString());
        }
    }

    // [AutoTest] Milestones / JobLevels (tests only; tests never save)
    private static void TestSetup(UserDataManager u)
    {
        var ms = AutoTest.Milestones?.Value ?? "";
        foreach (var name in ms.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Enum.TryParse<Milestone>(name, true, out var m)) SetMilestone(m, true);
        if (ms.Length > 0) Upkeep(u);   // release the milestone's jobs now, so a FirstJob switch below can take one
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
        int fj = AutoTest.FirstJob?.Value ?? 0;
        if (fj > 0 && u.OwnedCharacterList.Count > 0)
        {
            var c = u.OwnedCharacterList[0];
            if (JobData(c, fj) == null) new OwnedCharacterClient().ReleaseJob(c.Id, fj);
            var occ = new OwnedCharacterClient();
            occ.SwitchJob(c.Id, fj);
            occ.ChangeParameter(c.Id, fj);   // as the job menu: the job's stats and commands too
            occ.ChangeCommand(c.Id, fj);
            L($"test: [{c.Id}] switched to job {fj} (now {c.JobId})");
        }
        if (jl.Length > 0 || fj > 0) LogJobs(u);
    }

    // ---------- job level cap before Bahamut ----------
    // Spec sections 1 and 3: jobs stop at their last pre-Bahamut ability (CapFor) until Bahamut. FFV keeps OwnedJobData.Level (= abilities learned + 1)
    // and CurrentProficiency (total ABP); learned abilities follow from the level. Over the cap, the level and the ABP are
    // held at the 3rd ability's threshold ("halts cleanly"; nothing is banked). Clamped in the battle result FFV
    // builds (so no level-up is announced) and on the stored data as a safety net.
    internal static bool Capped => !Has(Milestone.Bahamut);

    private static bool Cap(OwnedJobData j)
    {
        if (j == null) return false;
        int cap = CapFor(j.Id);
        if (MaxLevel(j.Id) <= cap) return false;
        int lim = Threshold(j.Id, cap);
        bool changed = false;
        if (j.Level > cap + 1) { j.Level = cap + 1; changed = true; }
        if (lim != int.MaxValue && j.CurrentProficiency > lim) { j.CurrentProficiency = lim; changed = true; }
        return changed;
    }

    // content ids of abilities at learning level 4+ in jobs that have more than 3
    private static HashSet<int>? _aboveCap;
    private static HashSet<int> AboveCap()
    {
        if (_aboveCap != null) return _aboveCap;
        var set = new HashSet<int>();
        var lr = MasterManager.Instance?.GetList<Learning>();
        if (lr == null) return set;
        foreach (var kv in lr) if (kv.Value.Value1 > CapFor(kv.Value.JobId)) set.Add(kv.Value.ContentId);
        return _aboveCap = set;
    }

    private static void CapAll(UserDataManager u)
    {
        if (!Capped) return;
        foreach (var c in u.OwnedCharacterList)
        {
            if (c == null || c.characterStatusId < NewCharacters.FirstStatus || c.OwnedJobDataList == null) continue;
            foreach (var j in c.OwnedJobDataList)
                if (Cap(j)) L($"cap: [{c.Id}] job {j.Id} held at {CapFor(j.Id)} abilities (stored data)");
            // abilities above the cap that slipped through (FFV stores learned abilities per character)
            var ad = c.AbilityDictionary;
            if (ad == null) continue;
            foreach (var kv in ad)
            {
                var l = kv.Value;
                if (l == null) continue;
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    int id = l[i]?.Content?.Id ?? 0;
                    if (AboveCap().Contains(id)) { l.RemoveAt(i); L($"cap: [{c.Id}] ability content {id} removed (above the cap)"); }
                }
            }
        }
    }

    private static string Ids(Il2CppSystem.Collections.Generic.List<int> l)
    {
        var o = new List<string>();
        foreach (var x in l) o.Add(x.ToString());
        return string.Join(",", o);
    }

    private static void ResultPost(Last.Data.BattleResultData __result)
    {
        try
        {
            if (__result != null)
            {
                var items = new List<string>();
                if (__result.ItemList != null) foreach (var d in __result.ItemList) if (d != null) items.Add($"{d.ContentId}x{d.DropValue}");
                L($"spoils: gil {__result.GetGil} exp {__result.GetExp} abp {__result.GetAbp} items [{string.Join(",", items)}]; bag before the spoils: {StartItems.Summary()}");
            }
            if (AutoTest.On && __result?.CharacterList != null)
                foreach (var cd in __result.CharacterList)
                    if (cd?.LearningList != null && cd.LearningList.Count > 0)
                        L($"test: [{cd.AfterData?.Id}] learns {Ids(cd.LearningList)}");
            if (!Active || __result?.CharacterList == null) return;
            foreach (var cd in __result.CharacterList)
            {
                var a = cd?.AfterData;
                var b = cd?.BeforData;
                if (a == null || a.characterStatusId < NewCharacters.FirstStatus) continue;
                var ja = JobData(a, a.JobId);
                var jb = b != null ? JobData(b, b.JobId) : null;
                string before = jb != null ? $"L{jb.Level}/{jb.CurrentProficiency}" : "?";
                string after = ja != null ? $"L{ja.Level}/{ja.CurrentProficiency}" : "?";
                bool capped = Capped && ja != null && Cap(ja);
                if (capped && jb != null && ja.Level <= jb.Level) cd.IsJobLevelUp = false;
                L($"result: [{a.Id}] job {a.JobId} {before} -> {after}{(capped ? $" capped to L{ja!.Level}/{ja.CurrentProficiency}" : "")}, level-up {cd.IsJobLevelUp}");
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("[JOBS] result: " + e.Message); }
    }

    // ---------- Knight's White Magic Lv. 3 (spec: Bahamut perk, Job Lv. 4+) ----------
    // A 7th Knight ability after FFV's six (learning row 1001, exp_table row 1001 at 990 ABP): new rows only, so it is
    // learnable once the cap lifts. Same content as White Mage's "White Magic Lv. 3" (command ability: !White Lv. 1-3).
    internal const int KnightWhiteRow = 1001, KnightWhiteAbp = 990, KnightWhiteContent = 7001;
    private static bool _knightWhite;
    private static void KnightWhite()
    {
        if (_knightWhite) return;
        var mm = MasterManager.Instance;
        var lr = mm?.GetList<Learning>();
        var et = mm?.GetList<ExpTable>();
        var ct = mm?.GetList<Content>();
        if (lr == null || et == null || ct == null || !lr.ContainsKey(21)) return;
        int src = lr[21].ContentId;   // White Mage lv 3 = White Magic Lv. 3
        // own content row: FFV looks abilities up by content id (content -> learning job), so the Knight's copy needs its own id
        int content = KnightWhiteContent;
        if (!ct.ContainsKey(content))
        {
            var c = ct[src];
            ct.Add(content, new Content($"{content},{c.MesIdName},{c.MesIdBattle},{c.MesIdDescription},{c.IconId},{c.TypeId},{c.TypeValue}"));
        }
        if (!lr.ContainsKey(KnightWhiteRow)) lr.Add(KnightWhiteRow, new Learning($"{KnightWhiteRow},5,7,0,{Knight},{content}"));
        if (!et.ContainsKey(KnightWhiteRow)) et.Add(KnightWhiteRow, new ExpTable($"{KnightWhiteRow},101,{Knight},7,{KnightWhiteAbp}"));
        _knightWhite = true;
        L($"Knight learns content {content} (White Magic Lv. 3) at job level 7, {KnightWhiteAbp} ABP");
    }

    // ---------- job window lock ----------

    private static void Patch(HarmonyLib.Harmony h)
    {
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.Management.BattleResultProvider), nameof(Serial.FF5.Management.BattleResultProvider.Genelate)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(JobSystem), nameof(ResultPost)));
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.Management.SpcialFlagData), nameof(Serial.FF5.Management.SpcialFlagData.IsUsableCommand)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(JobSystem), nameof(UsablePost)));
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.UI.KeyInput.JobContentController), nameof(Serial.FF5.UI.KeyInput.JobContentController.SetData)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(JobSystem), nameof(SetDataPost)));
        h.Patch(HarmonyLib.AccessTools.Method(typeof(Serial.FF5.UI.KeyInput.JobChangeWindowController), nameof(Serial.FF5.UI.KeyInput.JobChangeWindowController.UpdateJobInfo)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(JobSystem), nameof(JobInfoPost)));
    }

    // the selected job's description says what a locked job still needs
    private static void JobInfoPost(Serial.FF5.UI.KeyInput.JobChangeWindowController __instance, OwnedCharacterData characterData, Job targetJob)
    {
        try
        {
            if (!Active || characterData == null || targetJob == null) return;
            string? why = Prerequisite(characterData, targetJob.Id);
            var t = __instance.view?.infoJobDescriptText;
            if (why == null || t == null) return;
            string need = why == "not unlocked" ? "Locked: not yet granted by a crystal." : $"Locked: needs {why}.";
            if (!t.text.Contains(need)) t.text = need + "\n" + t.text;
        }
        catch (Exception e) { Plugin.L.LogWarning("[JOBS] job info: " + e.Message); }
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
