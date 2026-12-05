using System;
using System.IO;
using System.Text;
using Last.Data.User;
using Last.Management;

namespace FFV.FF1Mod;

// Mode: Off | Try.
// Try: once, when NewGameHold reports the stock controller reached Select:
//   1. read BepInEx/party_test.txt
//        line 1: five entries "status[:job[:name]]", comma separated (default 1,2,3,4,5)
//        line 2: none | update | base | both   (stat recalc after the edit; default update)
//   2. call DataInitializeManager.CreateSpecifyPlayerCharacters(status1..status5)
//   3. per owned character (list order): set Name; if a job is given, add an OwnedJobData for it
//      (default ctor, Id/Level/CurrentProficiency set) unless one exists, then set JobId and recalc
//   4. log owned/corps/jobs/commands/natural stats before and after
// Experimental: do NOT save the game afterwards.
internal static class PartyTest
{
    internal static string Mode = "Off";
    private static bool _ran;

    private struct Spec { public int Status; public int Job; public string Name; }

    internal static void OnSelect()
    {
        if (Mode != "Try" || _ran) return;
        _ran = true;
        try
        {
            var specs = ReadSpecs(out string apply);
            var udm = UserDataManager.Instance();
            LogState("before", udm);
            var dim = DataInitializeManager.Instance();
            if (dim == null)
            {
                Plugin.L.LogWarning("[PARTYTEST] DataInitializeManager.Instance() is null; nothing called");
                return;
            }
            Plugin.L.LogInfo($"[PARTYTEST] calling CreateSpecifyPlayerCharacters({specs[0].Status},{specs[1].Status},{specs[2].Status},{specs[3].Status},{specs[4].Status}) apply={apply}");
            dim.CreateSpecifyPlayerCharacters(specs[0].Status, specs[1].Status, specs[2].Status, specs[3].Status, specs[4].Status);
            LogState("after create", udm);

            var list = udm.OwnedCharacterList;
            for (int i = 0; list != null && i < 5 && i < list.Count; i++)
            {
                var c = list[i];
                var s = specs[i];
                if (c == null) continue;
                try
                {
                    if (!string.IsNullOrEmpty(s.Name)) c.Name = s.Name;
                    if (s.Job > 0)
                    {
                        EnsureJobEntry(c, s.Job, i);
                        c.JobId = s.Job;
                    }
                    if (apply == "base" || apply == "both") c.SetBaseParameter(c.characterStatus, false);
                    if (apply == "update" || apply == "both") c.UpdateParameter();
                }
                catch (Exception e)
                {
                    Plugin.L.LogError($"[PARTYTEST] edit of owned[{i}] failed: {e}");
                }
            }
            LogState("after edit", udm);
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[PARTYTEST] failed: {e}");
        }
    }

    private static void EnsureJobEntry(OwnedCharacterData c, int job, int index)
    {
        var jobs = c.OwnedJobDataList;
        if (jobs == null)
        {
            Plugin.L.LogWarning($"[PARTYTEST] owned[{index}] OwnedJobDataList is null; cannot add job {job}");
            return;
        }
        for (int k = 0; k < jobs.Count; k++)
            if (jobs[k] != null && jobs[k].Id == job) return;

        var nj = new OwnedJobData();
        nj.Id = job;
        nj.Level = 1;
        nj.CurrentProficiency = 0;
        jobs.Add(nj);
        Plugin.L.LogInfo($"[PARTYTEST] owned[{index}] added job entry id={nj.Id} level={nj.Level}");
    }

    private static Spec[] ReadSpecs(out string apply)
    {
        var path = Path.Combine(BepInEx.Paths.BepInExRootPath, "party_test.txt");
        if (!File.Exists(path)) File.WriteAllText(path, "1,2,3,4,5\nupdate\n");
        var lines = File.ReadAllText(path).Replace("\r", "").Split('\n');
        var entries = lines[0].Trim().Split(',');
        apply = lines.Length > 1 && lines[1].Trim().Length > 0 ? lines[1].Trim().ToLowerInvariant() : "update";

        var specs = new Spec[5];
        for (int i = 0; i < 5; i++)
        {
            var sp = new Spec { Status = i + 1, Job = 0, Name = null };
            if (i < entries.Length)
            {
                var parts = entries[i].Trim().Split(':');
                if (parts.Length > 0 && int.TryParse(parts[0], out int st)) sp.Status = st;
                if (parts.Length > 1 && int.TryParse(parts[1], out int jb)) sp.Job = jb;
                if (parts.Length > 2) sp.Name = parts[2];
            }
            specs[i] = sp;
        }
        return specs;
    }

    private static void LogState(string label, UserDataManager u)
    {
        try
        {
            var l = u.OwnedCharacterList;
            var corps = u.corpsList;
            var cs = new StringBuilder();
            if (corps != null)
                for (int i = 0; i < corps.Count; i++) cs.Append(corps[i].CharacterId).Append(' ');
            Plugin.L.LogInfo($"[PARTYTEST] {label}: owned={(l == null ? -1 : l.Count)} corps={cs}");
            if (l == null) return;
            for (int i = 0; i < l.Count; i++)
            {
                var c = l[i];
                if (c == null) continue;
                var sb = new StringBuilder();
                sb.Append($"[PARTYTEST]   [{c.Id}] s{c.characterStatusId} j{c.JobId} '{c.Name}'");
                var p = c.Parameter;
                if (p != null)
                    sb.Append($" lv={p.ConfirmedLevel()} hp={p.NaturalMaxHp()} mp={p.NaturalMaxMp()} str={p.NaturalPower()} vit={p.NaturalVitality()} agi={p.NaturalAgility()} mag={p.NaturalMagic()}");
                try
                {
                    var cmds = c.CommandList;
                    sb.Append(" cmds=");
                    if (cmds != null) for (int k = 0; k < cmds.Count; k++) sb.Append(cmds[k].PrimaryKey()).Append(',');
                }
                catch (Exception e) { sb.Append($" (cmds err {e.Message})"); }
                try
                {
                    var jobs = c.OwnedJobDataList;
                    sb.Append(" jobs=");
                    if (jobs != null) for (int k = 0; k < jobs.Count; k++) sb.Append($"{jobs[k].Id}:L{jobs[k].Level},");
                    sb.Append(c.OwnedJob == null ? " ownedJob=NULL" : " ownedJob=ok");
                }
                catch (Exception e) { sb.Append($" (jobs err {e.Message})"); }
                Plugin.L.LogInfo(sb.ToString());
            }
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[PARTYTEST] {label}: describe failed: {e.Message}");
        }
    }
}
