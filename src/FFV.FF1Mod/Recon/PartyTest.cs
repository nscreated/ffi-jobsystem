using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Last.Data.User;
using Last.Management;

namespace FFV.FF1Mod;

// Mode: Off | Try.
// Try: once, when NewGameHold reports the stock controller reached Select:
//   1. read BepInEx/party_test.txt
//        line 1: five entries "status[:job[:name]]", comma separated (default 1,2,3,4,5)
//        line 2: comma list of: client | manual | update | base | corpsfix   (default client,corpsfix)
//          client   = OwnedCharacterClient.ReleaseJob + SwitchJob (client made by reflection)
//          manual   = add OwnedJobData by hand and set JobId (earlier method)
//          update   = OwnedCharacterData.UpdateParameter() afterwards
//          base     = SetBaseParameter(characterStatus,false) afterwards
//          corpsfix = write owned ids of the first four characters into the corps slots
//   2. call DataInitializeManager.CreateSpecifyPlayerCharacters(status1..status5)
//   3. apply names / jobs / options, log everything before and after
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
            var specs = ReadSpecs(out string opts);
            var set = opts.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool Has(string o) => set.Contains(o);

            var udm = UserDataManager.Instance();
            LogInitRows();
            LogState("before", udm);
            var dim = DataInitializeManager.Instance();
            if (dim == null)
            {
                Plugin.L.LogWarning("[PARTYTEST] DataInitializeManager.Instance() is null; nothing called");
                return;
            }
            Plugin.L.LogInfo($"[PARTYTEST] calling CreateSpecifyPlayerCharacters({specs[0].Status},{specs[1].Status},{specs[2].Status},{specs[3].Status},{specs[4].Status}) options={opts}");
            dim.CreateSpecifyPlayerCharacters(specs[0].Status, specs[1].Status, specs[2].Status, specs[3].Status, specs[4].Status);
            LogState("after create", udm);

            var list = udm.OwnedCharacterList;
            if (list == null) return;

            if (Has("corpsfix"))
            {
                var corps = udm.corpsList;
                for (int i = 0; corps != null && i < corps.Count && i < 4 && i < list.Count; i++)
                    if (corps[i] != null && list[i] != null) corps[i].CharacterId = list[i].Id;
                Plugin.L.LogInfo("[PARTYTEST] corps slots 1..4 rewritten to owned ids of list[0..3]");
            }

            OwnedCharacterClient client = Has("client") ? MakeClient() : null;
            for (int i = 0; i < 5 && i < list.Count; i++)
            {
                var c = list[i];
                var s = specs[i];
                if (c == null) continue;
                try
                {
                    if (!string.IsNullOrEmpty(s.Name)) c.Name = s.Name;
                    if (s.Job > 0) ApplyJob(c, s.Job, i, client, Has("manual"));
                    if (Has("base")) c.SetBaseParameter(c.characterStatus, false);
                    if (Has("update")) c.UpdateParameter();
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

    private static OwnedCharacterClient MakeClient()
    {
        try
        {
            var t = typeof(OwnedCharacterClient);
            foreach (var ci in t.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
                Plugin.L.LogInfo($"[PARTYTEST] OwnedCharacterClient ctor({string.Join(",", ci.GetParameters().Select(p => p.ParameterType.Name))})");
            var def = t.GetConstructor(Type.EmptyTypes);
            if (def == null)
            {
                Plugin.L.LogWarning("[PARTYTEST] OwnedCharacterClient has no parameterless ctor; client mode skipped");
                return null;
            }
            var o = (OwnedCharacterClient)def.Invoke(null);
            Plugin.L.LogInfo("[PARTYTEST] created OwnedCharacterClient via parameterless ctor");
            return o;
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[PARTYTEST] MakeClient failed: {e}");
            return null;
        }
    }

    private static void ApplyJob(OwnedCharacterData c, int job, int index, OwnedCharacterClient client, bool manual)
    {
        if (client != null)
        {
            try { client.ReleaseJob(c.Id, job); Plugin.L.LogInfo($"[PARTYTEST] owned[{index}] client.ReleaseJob({c.Id},{job}) ok"); }
            catch (Exception e) { Plugin.L.LogWarning($"[PARTYTEST] owned[{index}] ReleaseJob failed: {Short(e)}"); }
            try { client.SwitchJob(c.Id, job); Plugin.L.LogInfo($"[PARTYTEST] owned[{index}] client.SwitchJob({c.Id},{job}) ok"); }
            catch (Exception e) { Plugin.L.LogWarning($"[PARTYTEST] owned[{index}] SwitchJob failed: {Short(e)}"); }
        }
        if (manual)
        {
            EnsureJobEntry(c, job, index);
            c.JobId = job;
        }
    }

    private static string Short(Exception e)
    {
        var m = e.ToString().Replace("\r", "").Replace("\n", " | ");
        return m.Length > 300 ? m.Substring(0, 300) : m;
    }

    private static void EnsureJobEntry(OwnedCharacterData c, int job, int index)
    {
        var jobs = c.OwnedJobDataList;
        if (jobs == null) return;
        for (int k = 0; k < jobs.Count; k++)
            if (jobs[k] != null && jobs[k].Id == job) return;
        var nj = new OwnedJobData();
        nj.Id = job;
        nj.Level = 1;
        nj.CurrentProficiency = 0;
        jobs.Add(nj);
        Plugin.L.LogInfo($"[PARTYTEST] owned[{index}] added job entry id={job} by hand");
    }

    private static void LogInitRows()
    {
        try
        {
            var rows = Last.Data.Master.MasterManager.Instance.GetList<Last.Data.Master.InitializeData>();
            foreach (int id in new[] { 41, 42, 43 })
                if (rows.ContainsKey(id))
                {
                    var r = rows[id];
                    Plugin.L.LogInfo($"[PARTYTEST] initialize_data[{id}] {r.KeyName} = {r.Value1},{r.Value2}");
                }
                else Plugin.L.LogInfo($"[PARTYTEST] initialize_data[{id}] missing");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"[PARTYTEST] reading initialize_data failed: {Short(e)}");
        }
    }

    private static Spec[] ReadSpecs(out string opts)
    {
        var path = Path.Combine(BepInEx.Paths.BepInExRootPath, "party_test.txt");
        if (!File.Exists(path)) File.WriteAllText(path, "1,2,3,4,5\nclient,corpsfix\n");
        var lines = File.ReadAllText(path).Replace("\r", "").Split('\n');
        var entries = lines[0].Trim().Split(',');
        opts = lines.Length > 1 && lines[1].Trim().Length > 0 ? lines[1].Trim().ToLowerInvariant() : "client,corpsfix";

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
            Plugin.L.LogInfo($"[PARTYTEST] {label}: owned={(l == null ? -1 : l.Count)} corps={cs} slotIdx={u.CorpsSlotIndex}");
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
