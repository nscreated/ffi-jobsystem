using System;
using System.IO;
using System.Text;
using Last.Management;

namespace FFV.FF1Mod;

// Mode: Off | Try.
// Try: once, when NewGameHold reports the stock controller reached Select, read five ids from
// BepInEx/party_test.txt (comma separated, default 1,2,3,4,5), call
// DataInitializeManager.CreateSpecifyPlayerCharacters with them, and log owned/corps before and after.
// Experimental: do NOT save the game afterwards.
internal static class PartyTest
{
    internal static string Mode = "Off";
    private static bool _ran;

    internal static void OnSelect()
    {
        if (Mode != "Try" || _ran) return;
        _ran = true;
        try
        {
            var ids = ReadIds();
            var udm = UserDataManager.Instance();
            Plugin.L.LogInfo($"[PARTYTEST] before: {Describe(udm)}");
            var dim = DataInitializeManager.Instance();
            if (dim == null)
            {
                Plugin.L.LogWarning("[PARTYTEST] DataInitializeManager.Instance() is null; nothing called");
                return;
            }
            Plugin.L.LogInfo($"[PARTYTEST] calling CreateSpecifyPlayerCharacters({string.Join(",", ids)})");
            dim.CreateSpecifyPlayerCharacters(ids[0], ids[1], ids[2], ids[3], ids[4]);
            Plugin.L.LogInfo($"[PARTYTEST] after:  {Describe(udm)}");
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[PARTYTEST] failed: {e}");
        }
    }

    private static int[] ReadIds()
    {
        var path = Path.Combine(BepInEx.Paths.BepInExRootPath, "party_test.txt");
        if (!File.Exists(path)) File.WriteAllText(path, "1,2,3,4,5");
        var parts = File.ReadAllText(path).Trim().Split(',');
        var ids = new[] { 1, 2, 3, 4, 5 };
        for (int i = 0; i < 5 && i < parts.Length; i++)
            if (int.TryParse(parts[i].Trim(), out int v)) ids[i] = v;
        return ids;
    }

    // [ownedId:sStatus:jJob:'name'] ... corps=<characterId per slot>
    private static string Describe(UserDataManager u)
    {
        var sb = new StringBuilder();
        try
        {
            var l = u.OwnedCharacterList;
            sb.Append($"owned={(l == null ? -1 : l.Count)}");
            if (l != null)
                for (int i = 0; i < l.Count; i++)
                {
                    var c = l[i];
                    if (c == null) continue;
                    sb.Append($" [{c.Id}:s{c.characterStatusId}:j{c.JobId}:'{c.Name}']");
                }
            var corps = u.corpsList;
            sb.Append(" corps=");
            if (corps != null)
                for (int i = 0; i < corps.Count; i++) sb.Append($"{corps[i].CharacterId} ");
        }
        catch (Exception e) { sb.Append($" (describe error: {e.Message})"); }
        return sb.ToString();
    }
}
