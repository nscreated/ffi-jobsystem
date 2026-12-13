using System;
using HarmonyLib;
using Last.Data;
using Last.Interpreter;
using Last.Management;
using Last.Systems;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's Caravan (Map_20141 sc_e_0027): its two system calls open FFV's shop with our copies of FFI's product
/// groups (tools/items/gen.py CARAVAN): 妖精の瓶ショップ the Bottled Faerie (group 1037, FFI's purchase limit 1),
/// キャラバンショップ the tonics (1038, once the bottle is bought). The shop is FFV's own system-call helper
/// (SystemCall.Current.OpenShopCommon, as FFV's Tule and Karnak shops): it returns Core.Blank while the shop is open.
/// No FFI script sets ScenarioFlag1 27 (the script's branch to the tonics, and Gaia's map script): FFI's bottle shop
/// does, so ours sets it when the shop closes with the bottle in the bag.
/// </summary>
internal static class FfiCaravan
{
    private const int BottleGroup = 1037, TonicGroup = 1038;
    private const int BottleContent = 6059;                 // FFI content 59 (FfiItemRows.ContentMap)
    private const int Bought = 27;                          // FFI's ScenarioFlag1 27
    private static bool _open;

    // FFV's shop keeps a product's purchase limit against the bag's normal items only: a key item (the Bottled
    // Faerie, limit 1) could be bought again and again. A limited product the bag already holds can't be bought.
    internal static void Patch(Harmony h)
    {
        var post = new HarmonyMethod(typeof(FfiCaravan), nameof(CanBuyPost));
        h.Patch(AccessTools.Method(typeof(ShopUtility), nameof(ShopUtility.CanBuy), new[] { typeof(ShopProductData) }), postfix: post);
        h.Patch(AccessTools.Method(typeof(ShopUtility), nameof(ShopUtility.CanBuy), new[] { typeof(int), typeof(ShopProductData), typeof(Last.Data.User.OwnedItemData) }), postfix: post);
    }

    private static void CanBuyPost(ShopProductData target, ref bool __result)
    {
        if (!__result || target == null) return;
        try
        {
            if (target.Limit > 0 && target.ContentId >= 6000 && Count(target.ContentId) >= target.Limit) __result = false;
        }
        catch { }
    }

    // the bag's count of a content, key items included (OwnedItemClient.HasItem / HasImportantItem said false for
    // the Bottled Faerie with four in the bag)
    private static int Count(int content)
    {
        var udm = UserDataManager.Instance();
        int n = 0;
        foreach (var d in new[] { udm?.normalOwnedItems, udm?.importantOwendItems })
            if (d != null)
                foreach (var kv in d)
                    if (kv.Value != null && kv.Value.ContentId == content) n += kv.Value.Count;
        return n;
    }
    private static bool Has(int content) => Count(content) > 0;

    internal static int Bottle(MainCore mc) => Shop(BottleGroup, true);
    internal static int Tonics(MainCore mc) => Shop(TonicGroup, false);

    private static int Shop(int group, bool bottle)
    {
        try
        {
            bool first = !_open;
            if (first) Plugin.L.LogInfo($"[CARAVAN] shop {group} opens");
            _open = true;
            int r = Last.Interpreter.Instructions.SystemCall.Current.OpenShopCommon(group, first);
            if (r == Core.Blank) return r;
            _open = false;
            if (bottle && Has(BottleContent))
            {
                var to = FfiFlags.Map("ScenarioFlag1", Bought)!.Value;
                Last.Interpreter.DataStorage.instance.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag3, to.Index, 1);
                Plugin.L.LogInfo("[CARAVAN] the Bottled Faerie is bought: ScenarioFlag1 27 on");
            }
            Plugin.L.LogInfo($"[CARAVAN] shop {group} closed; Bottled Faerie x{Count(BottleContent)}");
            return r;
        }
        catch (Exception e)
        {
            _open = false;
            Plugin.L.LogError("[CARAVAN] " + e);
            return Core.Next;
        }
    }
}
