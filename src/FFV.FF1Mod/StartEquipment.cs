using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using Last.Management;

namespace FFV.FF1Mod;

// Starting equipment (switch [NewGame] StartEquipment = None | FFV, default None: user request 2026-12-10,
// "no equipment for the party on start, they need to buy it", as in FFI).
// None: after the party is built (PartyApply), every owned character's equipment is taken off
// (OwnedCharacterClient.RemoveAllEquip) and the items this put into the inventory are removed again, so they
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
        var before = Inventory(udm);
        var client = new OwnedCharacterClient();
        var worn = new StringBuilder();
        bool ok = true;
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c == null) continue;
            worn.Append($" [{c.Id}]").Append(Equipped(c));
            int id = c.Id;
            try { client.RemoveAllEquip(id); }
            catch (Exception e) { ok = false; Plugin.L.LogWarning($"[EQUIP] [{id}] RemoveAllEquip failed: {e.Message}"); }
        }
        // what RemoveAllEquip put into the bag: take it out again
        var items = new OwnedItemClient();
        var removed = new StringBuilder();
        foreach (var kv in Inventory(udm))
        {
            int had = before.TryGetValue(kv.Key, out var b) ? b.Count : 0;
            int extra = kv.Value.Count - had;
            if (extra <= 0) continue;
            try { items.RemoveOwnedItem(kv.Key, extra); removed.Append($" {kv.Value.Name} x{extra}"); }
            catch (Exception e) { ok = false; Plugin.L.LogWarning($"[EQUIP] remove item {kv.Key} failed: {e.Message}"); }
        }
        var left = new StringBuilder();
        for (int i = 0; i < list.Count; i++) if (list[i] != null) left.Append(Equipped(list[i]));
        Plugin.L.LogInfo($"[EQUIP] start equipment removed; was:{worn} | from bag:{(removed.Length > 0 ? removed.ToString() : " none")} | still worn:{(left.Length > 0 ? left.ToString() : " none")}");
        return ok && left.Length == 0;
    }

    // content id -> (count, name) of the normal inventory
    private static Dictionary<int, (int Count, string Name)> Inventory(UserDataManager udm)
    {
        var r = new Dictionary<int, (int, string)>();
        var d = udm.normalOwnedItems;
        if (d == null) return r;
        foreach (var kv in d)
            if (kv.Value != null) r[kv.Value.ContentId] = (kv.Value.Count, kv.Value.Name);
        return r;
    }

    // FFV fills free slots with placeholder items ("Empty" hand 59, "None" 175..177): system-message names
    private static bool Placeholder(Last.Data.User.OwnedItemData item)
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
