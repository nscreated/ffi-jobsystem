using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using Last.Management;

namespace FFV.FF1Mod;

// Starting equipment (switch [NewGame] StartEquipment = None | FFV, default None: user request 2026-12-10,
// "no equipment for the party on start, they need to buy it", as in FFI).
// None: after the party is built (PartyApply), every owned character's equipment is taken off
// (OwnedCharacterClient.RemoveAllEquip) and the pieces taken off are removed from the bag as well, so they
// are gone rather than moved to the bag. Other starting items (Potions etc.) stay.
internal static class StartEquipment
{
    internal static ConfigEntry<string> Mode;
    internal static bool Strip => Mode == null || Mode.Value == "None";

    internal static void Bind(ConfigFile cfg)
    {
        Mode = cfg.Bind("NewGame", "StartEquipment", "None",
            new ConfigDescription("None = the party starts with no equipment (buy it in town, as in FFI). FFV = FFV's starting equipment.",
                new AcceptableValueList<string>("None", "FFV")));
    }

    // Returns false if something failed (logged).
    internal static bool Apply(UserDataManager udm)
    {
        if (!Strip) return true;
        var list = udm.OwnedCharacterList;
        if (list == null) return false;
        var client = new OwnedCharacterClient();
        var worn = new StringBuilder();
        var taken = new Dictionary<int, (int Count, string Name)>();   // real equipment taken off: content id -> count
        bool ok = true;
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c == null) continue;
            worn.Append($" [{c.Id}]").Append(Equipped(c));
            if (c.EquipmentData != null)
                foreach (var kv in c.EquipmentData)
                    if (kv.Value != null && kv.Value.ContentId > 0 && !Placeholder(kv.Value))
                        taken[kv.Value.ContentId] = (taken.TryGetValue(kv.Value.ContentId, out var t) ? t.Count + 1 : 1, kv.Value.Name);
            int id = c.Id;
            try { client.RemoveAllEquip(id); }
            catch (Exception e) { ok = false; Plugin.L.LogWarning($"[EQUIP] [{id}] RemoveAllEquip failed: {e.Message}"); }
        }
        // RemoveAllEquip keeps the pieces in the bag (the bag count already included equipped copies, so it
        // does not change). Take out every copy of what was taken off: the bag also holds one spare set nobody
        // wears (6 Broadswords for 5 characters, seen 2026-12-10; probably the gear of the character FFV
        // creates first and replaces), which is starting equipment too.
        var items = new OwnedItemClient();
        var removed = new StringBuilder();
        var bag = udm.normalOwnedItems;
        foreach (var kv in taken)
        {
            int count = kv.Value.Count;
            if (bag != null) foreach (var b in bag) if (b.Value != null && b.Value.ContentId == kv.Key) count = Math.Max(count, b.Value.Count);
            try { items.RemoveOwnedItem(kv.Key, count); removed.Append($" {kv.Value.Name} x{count}"); }
            catch (Exception e) { ok = false; Plugin.L.LogWarning($"[EQUIP] remove item {kv.Key} failed: {e.Message}"); }
        }
        var left = new StringBuilder();
        for (int i = 0; i < list.Count; i++) if (list[i] != null) left.Append(Equipped(list[i]));
        Plugin.L.LogInfo($"[EQUIP] start equipment removed; was:{worn} | from bag:{(removed.Length > 0 ? removed.ToString() : " none")} | still worn:{(left.Length > 0 ? left.ToString() : " none")}");
        return ok && left.Length == 0;
    }

    // FFV fills free slots with placeholder items ("Empty" hand 59, "None" 175..177): system-message names
    internal static bool Placeholder(Last.Data.User.OwnedItemData item)
    {
        var name = item.content?.MesIdName;
        return name != null && name.StartsWith("MSG_SYSTEM_");
    }

    // party equipment for the self-test's result line
    internal static string Summary()
    {
        try
        {
            var l = UserDataManager.Instance()?.OwnedCharacterList;
            if (l == null) return "equip ?";
            var sb = new StringBuilder();
            for (int i = 0; i < l.Count; i++) if (l[i] != null) sb.Append($" [{l[i].Id}]").Append(Equipped(l[i]) is { Length: > 0 } e ? e : " -");
            return "equip" + sb;
        }
        catch (Exception e) { return "equip ?" + e.Message; }
    }

    private static string Equipped(Last.Data.User.OwnedCharacterData c)
    {
        var sb = new StringBuilder();
        var eq = c.EquipmentData;
        if (eq == null) return "";
        foreach (var kv in eq)
            if (kv.Value != null && kv.Value.ContentId > 0 && !Placeholder(kv.Value)) sb.Append($" {kv.Key}={kv.Value.Name}#{kv.Value.ContentId}");
        return sb.ToString();
    }
}
