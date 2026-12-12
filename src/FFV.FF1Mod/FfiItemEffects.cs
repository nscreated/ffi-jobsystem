using System;
using HarmonyLib;
using Last.Battle;
using Last.Data.Master;
using Last.Management;
using Last.Systems;

namespace FFV.FF1Mod;

/// <summary>
/// Effects for the FFI items FFV has no counterpart for (docs/ITEMS.md). FFV's consumables all run on per-item code
/// (function 23, Unique: Hi-Potion heals 500 though its row says 100), which a copied row does not get, and FFV
/// never runs the Recovery function for items. So:
/// - X-Potion: all HP; Dry Ether: all MP;
/// - Sleeping Bag: half of max HP to the party (FFI: "partially restores the party's HP"; Tent and Cottage are FFV's).
/// In battle FFV drops a copied item's act before computing anything, so the act becomes a cast of a matching ability
/// when it is decided; in the menu OwnedItemClient.UseFunction / IsUseFunction / UseNontargetFunction do it.
/// </summary>
internal static class FfiItemEffects
{
    private static int XPotion => FfiItems.Ours(4);
    private static int DryEther => FfiItems.Ours(7);
    private static int SleepingBag => FfiItems.Ours(17);

    private static void L(string s) => Plugin.L.LogInfo("[ITEMS] " + s);

    internal static void Patch(Harmony h)
    {
        // after other ActDecision prefixes (the self-test's item acts come from one)
        h.Patch(AccessTools.Method(typeof(BattleStatusControlInfo), nameof(BattleStatusControlInfo.ActDecision)),
            prefix: new HarmonyMethod(typeof(FfiItemEffects), nameof(DecisionPre)) { priority = Priority.Last });
        var c = typeof(OwnedItemClient);
        h.Patch(AccessTools.Method(c, nameof(OwnedItemClient.UseFunction), new[] { typeof(int), typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>) }),
            prefix: new HarmonyMethod(typeof(FfiItemEffects), nameof(UsePre)));
        // a prefix: FFV's own check throws for these items (its function lookup has nothing for a copied row)
        h.Patch(AccessTools.Method(c, nameof(OwnedItemClient.IsUseFunction)),
            prefix: new HarmonyMethod(typeof(FfiItemEffects), nameof(IsUsePre)));
        h.Patch(AccessTools.Method(c, nameof(OwnedItemClient.UseNontargetFunction)),
            prefix: new HarmonyMethod(typeof(FfiItemEffects), nameof(UseNontargetPre)));
    }

    // ---- battle ----
    // an X-Potion / Dry Ether act becomes a cast of the matching ability (FFV's Mix X-Potion, 216; FfiItemRows'
    // Dry Ether, an MP-only copy of the Mix Elixir), and the item is taken from the bag here (the cast does not)
    private static void DecisionPre(BattleStatusControlInfo __instance, ref BattleActData battleActData)
    {
        try
        {
            var act = battleActData;
            if (act?.itemList == null || act.itemList.Count == 0 || act.AttackUnitData?.TryCast<BattlePlayerData>() == null) return;
            int content = act.itemList[0].ContentId;
            int ability = content == XPotion ? FfiItemRows.XPotionAbility : content == DryEther ? FfiItemRows.DryEtherAbility : 0;
            if (ability == 0 || act.TargetUnitDatas == null) return;
            var cast = ActUtility.CreateEnemyAiBattleActData(ability, act.AttackUnitData, act.TargetUnitDatas, act.CurrentActType);
            if (cast == null) { L($"battle: no act for ability {ability}"); return; }
            cast.Command = act.Command;
            cast.usedContentId = content;
            new OwnedItemClient().RemoveOwnedItem(content, 1);
            battleActData = cast;
            L($"battle: {(content == XPotion ? "X-Potion" : "Dry Ether")} -> ability {ability} on {act.TargetUnitDatas.Length} target(s)");
        }
        catch (Exception e) { Plugin.L.LogWarning("[ITEMS] battle: " + e.Message); }
    }

    // ---- menu ----
    private static Last.Data.User.OwnedCharacterData? Character(int id)
    {
        var l = UserDataManager.Instance()?.OwnedCharacterList;
        if (l != null) foreach (var c in l) if (c != null && c.Id == id) return c;
        return null;
    }

    private static bool Needs(Last.Data.User.OwnedCharacterData c, int content)
    {
        var p = c.Parameter;
        if (p == null || p.CurrentHP <= 0) return false;                      // not on the fallen, as FFV's potions
        return content == DryEther ? p.CurrentMP < p.ConfirmedMaxMp() : p.CurrentHP < p.ConfirmedMaxHp();
    }

    private static bool UsePre(OwnedItemClient __instance, int contentId, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> targetIds)
    {
        try
        {
            if (contentId != XPotion && contentId != DryEther) return true;
            int n = 0;
            if (targetIds != null)
                foreach (int id in targetIds)
                {
                    var c = Character(id);
                    if (c?.Parameter == null || !Needs(c, contentId)) continue;
                    if (contentId == XPotion) c.Parameter.CurrentHP = c.Parameter.ConfirmedMaxHp();
                    else c.Parameter.CurrentMP = c.Parameter.ConfirmedMaxMp();
                    n++;
                }
            if (n > 0) __instance.RemoveOwnedItem(contentId, 1);
            L($"menu: {(contentId == XPotion ? "X-Potion" : "Dry Ether")} on {n} character(s)");
            return false;
        }
        catch (Exception e) { Plugin.L.LogWarning("[ITEMS] menu: " + e.Message); return true; }
    }

    private static bool IsUsePre(int contentId, int targetId, ref bool __result)
    {
        try
        {
            if (contentId != XPotion && contentId != DryEther) return true;
            var c = Character(targetId);
            __result = c != null && Needs(c, contentId);
            return false;
        }
        catch (Exception e) { Plugin.L.LogWarning("[ITEMS] menu check: " + e.Message); return true; }
    }

    private static bool UseNontargetPre(OwnedItemClient __instance, int contentId, Il2CppSystem.Action<bool> callback)
    {
        try
        {
            if (contentId != SleepingBag) return true;
            var udm = UserDataManager.Instance();
            int n = 0;
            if (udm?.OwnedCharacterList != null)
                foreach (var c in udm.OwnedCharacterList)
                {
                    var p = c?.Parameter;
                    if (p == null || p.CurrentHP <= 0) continue;
                    p.CurrentHP = Math.Min(p.ConfirmedMaxHp(), p.CurrentHP + p.ConfirmedMaxHp() / 2);
                    n++;
                }
            __instance.RemoveOwnedItem(contentId, 1);
            L($"menu: Sleeping Bag on {n} character(s)");
            callback?.Invoke(true);
            return false;
        }
        catch (Exception e) { Plugin.L.LogWarning("[ITEMS] sleeping bag: " + e.Message); return true; }
    }
}
