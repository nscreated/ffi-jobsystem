using System;
using Last.Management;

namespace FFV.FF1Mod;

// Mode: Off | Try.
// Try: once, when NewGameHold reports the stock controller reached Select, call
// DataInitializeManager.CreateSpecifyPlayerCharacters(1,2,3,4,5) and log the owned count
// before and after. Use DumpParty=Log to see the resulting owned list and corps.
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
            var udm = UserDataManager.Instance();
            Plugin.L.LogInfo($"[PARTYTEST] before: owned={Count(udm)}");
            var dim = DataInitializeManager.Instance();
            if (dim == null)
            {
                Plugin.L.LogWarning("[PARTYTEST] DataInitializeManager.Instance() is null; nothing called");
                return;
            }
            Plugin.L.LogInfo("[PARTYTEST] calling CreateSpecifyPlayerCharacters(1,2,3,4,5)");
            dim.CreateSpecifyPlayerCharacters(1, 2, 3, 4, 5);
            Plugin.L.LogInfo($"[PARTYTEST] after: owned={Count(udm)}");
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[PARTYTEST] failed: {e}");
        }
    }

    private static int Count(UserDataManager u)
    {
        try
        {
            var l = u == null ? null : u.OwnedCharacterList;
            return l == null ? -1 : l.Count;
        }
        catch { return -2; }
    }
}
