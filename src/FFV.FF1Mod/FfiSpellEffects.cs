using System;
using System.Collections.Generic;
using Last.Data.Master;

namespace FFV.FF1Mod;

// FFI's spell animations for the common spells (GameContext). Both games draw most spells with the shared ef_ff0
// effects; for six spells FFV drew its own ef_ff5 versions instead, while it still ships the ef_ff0 ones (bundles and
// battle_effect_asset rows). With FFI as the game, every ability using one of those ef_ff5 effects uses FFI's
// ef_ff0 effect (and its sound) instead, in memory: Fira, Blizzara, Blizzaga, Thunder, Thundara, Thundaga.
// (FFI-only effects, ef_ff1_* and ef_ff0 quake / blind / fear ..., need FFI's bundles: not yet.)
internal static class FfiSpellEffects
{
    private static readonly Dictionary<int, int> Swap = new()
    {
        [399] = 15,   // ef_ff5_fira -> ef_ff0_fira
        [400] = 21,   // ef_ff5_blizzara -> ef_ff0_blizzara
        [401] = 19,   // ef_ff5_thunga -> ef_ff0_thunga
        [402] = 22,   // ef_ff5_blizzaga -> ef_ff0_blizzaga
        [403] = 17,   // ef_ff5_thunder -> ef_ff0_thunder
        [404] = 18,   // ef_ff5_thundara -> ef_ff0_thundara
    };

    private static bool _done;

    // Call until it returns true (master data ready).
    internal static bool Ensure()
    {
        if (_done) return true;
        if (!GameContext.Ffi) return _done = true;
        try
        {
            var mm = MasterManager.Instance;
            var abilities = mm?.GetList<Ability>();
            var effects = mm?.GetList<BattleEffectAsset>();
            if (abilities == null || abilities.Count == 0 || effects == null || effects.Count == 0) return false;
            foreach (var to in Swap.Values)
                if (!effects.ContainsKey(to)) { Plugin.L.LogWarning($"[EFFECTS] no effect row {to}: FFV's effects stay"); return _done = true; }
            int n = 0;
            foreach (var kv in abilities)
                if (Swap.TryGetValue(kv.Value.BattleEffectAssetId, out int to)) { kv.Value.BattleEffectAssetId = to; n++; }
            Plugin.L.LogInfo($"[EFFECTS] FFI's ef_ff0 effects for {n} abilities (Fira, Blizzara/ga, Thunder/ara/aga)");
        }
        catch (Exception e) { Plugin.L.LogError("[EFFECTS] " + e); }
        return _done = true;
    }
}
