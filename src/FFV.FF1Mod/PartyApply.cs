using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Last.Data.User;
using Last.Management;

namespace FFV.FF1Mod;

internal struct PartyChoice
{
    public int Status;   // character_status id (FFV: 1 Bartz, 2 Lenna, 3 Galuf, 4 Faris, 5 Krile)
    public int Job;      // FFV job id (1 Freelancer ... 22 Mime); 0 = leave the status row's job
    public string Name;  // null/empty = keep the status row's name
    public override string ToString() => $"{Status}:{Job}:{Name}";
}

// MO-7: build the starting party from four choices, using the recipe confirmed in MO-2 runs F, G, H:
//   1. DataInitializeManager.CreateSpecifyPlayerCharacters(s1, s2, s3, s4, reserve)  (needs five ids)
//   2. corps fix: corps slots 1..4 = owned ids 1..4 (duplicates otherwise all point at the first one)
//   3. UserDataClient.AddReleaseJob(job) once per distinct job (global: every character can then use it)
//   4. per character: OwnedCharacterClient.ReleaseJob + SwitchJob (job stats, additive on the status row),
//      ChangeParameter, ChangeCommand (job command), then the name.
//   5. starting equipment taken off and discarded (StartEquipment, [NewGame] StartEquipment = None).
//   6. starting items removed, as in FFI (StartItems, [NewGame] StartItems = FFI).
// Must run while the stock new-game controller is at Select (before MainGame loads).
// FFV's new-game call also creates a 5th character outside the party. With FFV's roster it is Krile, an
// ordinary owned character (MASTER-PLAN rule 7); with the new roster it is dropped again (owned list).
internal static class PartyApply
{
    // FFV roster: Krile; new roster: the first new character (sub-milestone 2).
    internal static int ReserveStatus => NewCharacters.On ? NewCharacters.ReserveStatus : 5;
    internal const string FileName = "ff1-party.txt";
    internal const string DefaultFile =
        "# Four party members: status:job:name, comma separated (job and name optional).\n" +
        "# Status: 1 Bartz, 2 Lenna, 3 Galuf, 4 Faris, 5 Krile; 7..10 the new party members' own rows (any job), 11 the hidden 5th's. Duplicates work but break rule 7.\n" +
        "# Jobs: 1 Freelancer, 2 Thief, 3 Monk, 4 Red Mage, 5 White Mage, 6 Black Mage, 7 Knight, 20 Mystic Knight, 21 Beastmaster.\n" +
        "1:20:Bartz,2:5:Lenna,3:3:Galuf,4:2:Faris\n";

    internal static string FilePath => Path.Combine(BepInEx.Paths.BepInExRootPath, FileName);

    // Reads BepInEx/ff1-party.txt (created with the default party if missing). First non-comment line.
    internal static PartyChoice[] ReadFile()
    {
        if (!File.Exists(FilePath)) File.WriteAllText(FilePath, DefaultFile);
        string line = null;
        foreach (var raw in File.ReadAllLines(FilePath))
        {
            var l = raw.Trim();
            if (l.Length == 0 || l.StartsWith("#")) continue;
            line = l;
            break;
        }
        var entries = (line ?? "").Split(',');
        var four = new PartyChoice[4];
        for (int i = 0; i < 4; i++)
        {
            var c = new PartyChoice { Status = i + 1, Job = 0, Name = null };
            if (i < entries.Length)
            {
                var p = entries[i].Trim().Split(':');
                if (p.Length > 0 && int.TryParse(p[0], out int s)) c.Status = s;
                if (p.Length > 1 && int.TryParse(p[1], out int j)) c.Job = j;
                if (p.Length > 2 && p[2].Trim().Length > 0) c.Name = p[2].Trim();
            }
            four[i] = c;
        }
        return four;
    }

    internal static bool Apply(PartyChoice[] four)
    {
        if (four == null || four.Length != 4) { Plugin.L.LogError("[PARTY+] need exactly four choices"); return false; }
        if (NewCharacters.On || Array.Exists(four, c => c.Status >= NewCharacters.FirstStatus)) NewCharacters.Ensure();
        Plugin.L.LogInfo($"[PARTY+] apply {string.Join(", ", four)} (reserve status {ReserveStatus})");
        try
        {
            var udm = UserDataManager.Instance();
            var dim = DataInitializeManager.Instance();
            if (udm == null || dim == null) { Plugin.L.LogError("[PARTY+] managers not ready; nothing applied"); return false; }

            foreach (var c in four) NewCharacters.SetCreationJob(c.Status, c.Job);
            dim.CreateSpecifyPlayerCharacters(four[0].Status, four[1].Status, four[2].Status, four[3].Status, ReserveStatus);
            var list = udm.OwnedCharacterList;
            if (list == null || list.Count < 4) { Plugin.L.LogError($"[PARTY+] owned list has {list?.Count ?? -1} entries after create"); return false; }

            var corps = udm.corpsList;
            for (int i = 0; corps != null && i < corps.Count && i < 4; i++)
                if (corps[i] != null && list[i] != null) corps[i].CharacterId = list[i].Id;

            var userClient = new UserDataClient();
            var client = new OwnedCharacterClient();
            var released = new HashSet<int>(ReleasedJobs(udm));
            foreach (var c in four)
                if (c.Job > 0 && released.Add(c.Job))
                    Try($"AddReleaseJob({c.Job})", () => userClient.AddReleaseJob(c.Job));

            bool ok = true;
            for (int i = 0; i < 4; i++)
            {
                var ch = list[i];
                var want = four[i];
                if (ch == null) { ok = false; continue; }
                if (want.Job > 0)
                {
                    int id = ch.Id, job = want.Job;
                    ok &= Try($"[{id}] ReleaseJob({job})", () => client.ReleaseJob(id, job));
                    ok &= Try($"[{id}] SwitchJob({job})", () => client.SwitchJob(id, job));
                    ok &= Try($"[{id}] ChangeParameter({job})", () => client.ChangeParameter(id, job));
                    ok &= Try($"[{id}] ChangeCommand({job})", () => client.ChangeCommand(id, job));
                    if (ch.JobId != job) { ok = false; Plugin.L.LogWarning($"[PARTY+] [{id}] JobId is {ch.JobId}, wanted {job}"); }
                }
                if (!string.IsNullOrEmpty(want.Name)) ch.Name = want.Name;
            }
            // Characters outside the party keep their creation job; give them that job's parameters too.
            // Found through corpsList, never by position (MASTER-PLAN rule 7: any number of owned characters).
            var inParty = new HashSet<int>();
            for (int i = 0; corps != null && i < corps.Count; i++)
                if (corps[i] != null) inParty.Add(corps[i].CharacterId);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var ch = list[i];
                if (ch == null || inParty.Contains(ch.Id)) continue;
                int rid = ch.Id, rjob = ch.JobId;
                // the new roster has no 5th member: FFV's call needs a fifth id (status 11, a placeholder row),
                // and the character it makes leaves the owned list again (user decision 2026-12-13). A future
                // large roster adds characters by id (rule 7); nothing counts on there being five.
                if (NewCharacters.On) { list.RemoveAt(i); Plugin.L.LogInfo($"[PARTY+] [{rid}] the call's 5th character dropped"); continue; }
                Try($"[{rid}] reserve ChangeParameter({rjob})", () => client.ChangeParameter(rid, rjob));
            }
            ok &= StartEquipment.Apply(udm);
            ok &= StartItems.Apply(udm);
            ok &= StartEquipment.Give(udm);
            ok &= UpdateHpMp(list);
            Log(ok ? "applied" : "applied WITH PROBLEMS", udm);
            return ok;
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[PARTY+] apply failed: " + e);
            return false;
        }
    }

    private static bool Try(string what, Action a)
    {
        try { a(); return true; }
        catch (Exception e) { Plugin.L.LogWarning($"[PARTY+] {what} failed: {e.Message}"); return false; }
    }

    private static List<int> ReleasedJobs(UserDataManager u)
    {
        var r = new List<int>();
        try
        {
            var l = u.ReleasedJobs;
            if (l != null) for (int i = 0; i < l.Count; i++) if (l[i] != null) r.Add(l[i].Id);
        }
        catch { }
        return r;
    }

    // FFV sets max HP/MP at creation from the stats of that moment; ChangeParameter (job switch) does not
    // touch them. Recompute with FFV's own formula (UpdateMaxHP/MP), then fill current HP/MP.
    private static bool UpdateHpMp(Il2CppSystem.Collections.Generic.List<Last.Data.User.OwnedCharacterData> list)
    {
        var jp = Serial.ProviderManager.instance?.JobInfomationProvider;
        if (jp == null) { Plugin.L.LogWarning("[PARTY+] no JobInfomationProvider; max HP/MP not updated"); return false; }
        bool ok = true;
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c == null) continue;
            ok &= Try($"[{c.Id}] UpdateMaxHP/MP", () =>
            {
                var r = c;
                jp.UpdateMaxHP(ref r);
                jp.UpdateMaxMP(ref r);
                var p = c.Parameter;   // RestoreCurrentHpAndMp leaves current at 0 here (tested); set it directly
                p.CurrentHP = p.ConfirmedMaxHp();
                p.CurrentMP = p.ConfirmedMaxMp();
            });
        }
        return ok;
    }

    internal static void Log(string label, UserDataManager u)
    {
        try
        {
            var l = u.OwnedCharacterList;
            var cs = new StringBuilder();
            var corps = u.corpsList;
            if (corps != null) for (int i = 0; i < corps.Count; i++) cs.Append(corps[i].CharacterId).Append(' ');
            Plugin.L.LogInfo($"[PARTY+] {label}: owned={l?.Count ?? -1} corps={cs}released=[{string.Join(" ", ReleasedJobs(u))}]");
            if (l == null) return;
            for (int i = 0; i < l.Count; i++)
            {
                var c = l[i];
                if (c == null) continue;
                var sb = new StringBuilder($"[PARTY+]   [{c.Id}] s{c.characterStatusId} j{c.JobId} '{c.Name}'");
                var p = c.Parameter;
                if (p != null)
                    sb.Append($" lv={p.ConfirmedLevel()} exp={c.CurrentExp} hp={p.CurrentHP}/{p.ConfirmedMaxHp()} mp={p.CurrentMP}/{p.ConfirmedMaxMp()} str={p.NaturalPower()} vit={p.NaturalVitality()} agi={p.NaturalAgility()} mag={p.NaturalMagic()}");
                var cmds = c.CommandList;
                sb.Append(" cmds=");
                if (cmds != null) for (int k = 0; k < cmds.Count; k++) sb.Append(cmds[k].PrimaryKey()).Append(',');
                Plugin.L.LogInfo(sb.ToString());
            }
        }
        catch (Exception e) { Plugin.L.LogWarning($"[PARTY+] {label}: log failed: {e.Message}"); }
    }
}
