using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using Last.Management;

namespace FFV.FF1Mod;

// Starting items (switch [NewGame] StartItems = FFI | FFV, default FFI; MASTER-PLAN 2.4).
// FFI starts with no items (FFI initialize_data has no INIT_ITEM rows); FFV gives 3 Potions and the key item
// Memento (INIT_ITEM_1/2). FFI: after the party is built (PartyApply), the bag (normal and key items) is
// emptied. FFV's slot placeholders ("Empty" / "None" items, StartEquipment.Placeholder) are kept: the
// engine fills empty equipment slots with them. FFV's initialize_data rows are left as they are (coexistence rule: add, never overwrite).
internal static class StartItems
{
    internal static ConfigEntry<string> Mode;
    internal static bool Ffi => GameContext.Ffi && (Mode == null || Mode.Value == "FFI");

    internal static void Bind(ConfigFile cfg)
    {
        Mode = cfg.Bind("NewGame", "StartItems", "FFI",
            new ConfigDescription("FFI = start with an empty bag, as in FFI. FFV = FFV's starting items (3 Potions, Memento).",
                new AcceptableValueList<string>("FFI", "FFV")));
    }

    // Returns false if something failed (logged).
    internal static bool Apply(UserDataManager udm)
    {
        if (!Ffi) return true;
        string before = Summary();
        var client = new OwnedItemClient();
        bool ok = true;
        foreach (var (contentId, count) in Items(udm))
        {
            try { client.RemoveOwnedItem(contentId, count); }
            catch (Exception e) { ok = false; Plugin.L.LogWarning($"[ITEMS] remove {contentId} x{count} failed: {e.Message}"); }
        }
        string after = Summary();
        Plugin.L.LogInfo($"[ITEMS] starting items removed; was: {before} | now: {after}");
        return ok && Items(udm).Count == 0;
    }

    // (content id, count) of every normal and key item in the bag
    private static List<(int, int)> Items(UserDataManager udm)
    {
        var r = new List<(int, int)>();
        foreach (var d in new[] { udm.normalOwnedItems, udm.importantOwendItems })
        {
            if (d == null) continue;
            foreach (var kv in d)
                if (kv.Value != null && kv.Value.Count > 0 && !StartEquipment.Placeholder(kv.Value)) r.Add((kv.Value.ContentId, kv.Value.Count));
        }
        return r;
    }

    // the bag for logs and the self-test's result line
    internal static string Summary()
    {
        try
        {
            var udm = UserDataManager.Instance();
            if (udm == null) return "items ?";
            var sb = new StringBuilder();
            foreach (var d in new[] { udm.normalOwnedItems, udm.importantOwendItems })
            {
                if (d == null) continue;
                foreach (var kv in d)
                    if (kv.Value != null && kv.Value.Count > 0 && !StartEquipment.Placeholder(kv.Value)) sb.Append($" {kv.Value.Name}#{kv.Value.ContentId} x{kv.Value.Count}");
            }
            return "items" + (sb.Length > 0 ? sb.ToString() : " none");
        }
        catch (Exception e) { return "items ?" + e.Message; }
    }
}
