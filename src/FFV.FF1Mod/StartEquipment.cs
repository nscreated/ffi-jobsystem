using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using Last.Data.Master;
using Last.Defaine;
using Last.Management;

namespace FFV.FF1Mod;

// Starting equipment (switch [NewGame] StartEquipment = FFI | None | FFV, default FFI).
// FFI (user request 2026-12-10, "give everybody the knife and clothes", FFI PR's start): FFV's equipment is
// taken off as for None, then (after StartItems has emptied the bag) every owned character gets a Knife and
// Clothes, equipped: FFV's Knife (FFI's Knife merges into it, FfiItems.Ours(63) = content 60) and FFI's Clothes
// row (FfiItems, docs/ITEMS.md; content 6134). With
// [Items] Equipment = Off, FFV's Knife (content 60) and a Clothes row of its own (armor 1005, content 6134, every
// job) instead. FFV's rows are untouched.
// None: after the party is built (PartyApply), every owned character's equipment is taken off
// (OwnedCharacterClient.RemoveAllEquip) and the pieces taken off are removed from the bag as well, so they
// are gone rather than moved to the bag. Other starting items (Potions etc.) stay.
internal static class StartEquipment
{
    internal static ConfigEntry<string> Mode;
    internal static bool Strip => GameContext.Ffi && (Mode == null || Mode.Value != "FFV");
    private static bool Ffi => GameContext.Ffi && (Mode == null || Mode.Value == "FFI");

    internal const int Clothes = 6134, ClothesArmor = 1005;
    internal static int Knife => FfiItems.On ? FfiItems.Ours(63) : 60;     // FFI content 63 = FFI's Knife
    // FFI's armor row 5 (Clothes), equip_job_group 13 (FFI: everyone) -> FFV's group 1 (every job); same columns
    private const string ClothesRow = "1005,5,1,1,3,1,0,2,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,8,4,0,None";
    private const string ClothesName = "MSG_FF1_ARMOR_NAME_01", ClothesInfo = "MSG_FF1_ARMOR_INF_01";

    internal static void Bind(ConfigFile cfg)
    {
        Mode = cfg.Bind("NewGame", "StartEquipment", "FFI",
            new ConfigDescription("FFI = everybody starts with a Knife and Clothes, as in FFI. None = no equipment (buy it in town). FFV = FFV's starting equipment.",
                new AcceptableValueList<string>("FFI", "None", "FFV")));
    }

    // FFI's Clothes as new rows + text; safe to call more than once.
    private static void EnsureRows()
    {
        if (FfiItems.On && FfiItems.EnsureRows()) return;
        var mm = MasterManager.Instance;
        var armors = mm.GetList<Armor>();
        var contents = mm.GetList<Content>();
        if (!armors.ContainsKey(ClothesArmor)) armors.Add(ClothesArmor, new Armor(ClothesRow));
        if (!contents.ContainsKey(Clothes)) contents.Add(Clothes, new Content($"{Clothes},{ClothesName},None,{ClothesInfo},0,3,{ClothesArmor}"));
        var dict = MessageManager.Instance?.GetMessageDictionary();
        if (dict != null)
        {
            if (!dict.ContainsKey(ClothesName)) dict.Add(ClothesName, "<IC_CLTH>Clothes");
            if (!dict.ContainsKey(ClothesInfo)) dict.Add(ClothesInfo, "Ordinary clothing.");
        }
    }

    // FFI: Knife (right hand) and Clothes (body) for every owned character. Runs after StartItems.Apply,
    // which would otherwise empty them out of the bag. Returns false if something failed (logged).
    internal static bool Give(UserDataManager udm)
    {
        if (!Ffi) return true;
        var list = udm.OwnedCharacterList;
        if (list == null) return false;
        bool ok = true;
        try
        {
            EnsureRows();
            int n = 0;
            for (int i = 0; i < list.Count; i++) if (list[i] != null) n++;
            var items = new OwnedItemClient();
            items.AddOwnedItem(Knife, n);
            items.AddOwnedItem(Clothes, n);
            var client = new OwnedCharacterClient();
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null) continue;
                int id = c.Id;
                foreach (var (slot, content) in new[] { (EquipSlotType.Slot1, Knife), (EquipSlotType.Slot3, Clothes) })
                {
                    var item = BagItem(udm, content);
                    if (item == null) { ok = false; Plugin.L.LogWarning($"[EQUIP] [{id}] item {content} not in the bag"); continue; }
                    try { client.SetEquip(id, slot, item); }
                    catch (Exception e) { ok = false; Plugin.L.LogWarning($"[EQUIP] [{id}] SetEquip({slot}, {content}) failed: {e.Message}"); }
                }
            }
        }
        catch (Exception e) { ok = false; Plugin.L.LogError("[EQUIP] FFI start equipment failed: " + e); }
        Plugin.L.LogInfo($"[EQUIP] FFI start equipment: {Summary()} | bag: {StartItems.Summary()}");
        return ok;
    }

    private static Last.Data.User.OwnedItemData BagItem(UserDataManager udm, int content)
    {
        var bag = udm.normalOwnedItems;
        if (bag != null) foreach (var b in bag) if (b.Value != null && b.Value.ContentId == content) return b.Value;
        return null;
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
