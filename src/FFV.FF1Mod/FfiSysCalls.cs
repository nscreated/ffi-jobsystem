using System;
using System.Collections.Generic;
using Last.Interpreter;
using Last.Interpreter.Instructions;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's own system calls in its event scripts (FFI code, not FFV's), added to FFV's SystemCallTable under FFI's
/// names, as Opening does for the opening's (docs/PLAN-PHASE6.md). Each does the nearest FFV thing:
///   MapEntryRoofControl  a map's entry script (155 uses): FFI shows a map's roofs from outside and hides them
///                        inside; FfiRoofs does that every frame by the party's level, so nothing to do here.
///   屋根(開く) (roof open) a door's script: the same.
///   カヌーの入手 (get canoe) FFI's canoe is its ScenarioFlag1 22, which the script sets itself (FfiVehicles).
///   潜水艦潜る / さらに潜る / 浮上 / さらに浮上, グラデーション非表示 (submarine dive / surface, hide the gradient):
///                        the look of Onrac's dive; the script changes map itself.
///   プロローグメッセージ (prologue text, after the bridge): FfiPrologue.
///   水面固定 / 水面固定解除 (water surface fixed / released, the bridge cutscene on map 1121): nothing yet.
///   黄色 / 赤色 / 青色 / 緑色クリスタル点灯 (a crystal lights), クラスチェンジ (class change): FfiCrystals (milestone,
///                        summon, FFV's "Learned ...!").
///   展望台を覗く (look through the observatory): FfiObservatory (waits while the map shows the view).
///   エンディングメッセージ, スタッフロールテキスト生成 / メッセージ (the epilogue, the staff roll): FfiEnding.
///   妖精の瓶ショップ / キャラバンショップ (the Caravan's bottle / tonics shops): FfiCaravan (FFV's shop).
/// 船の入手 and 飛行船の入手 (ship, airship) never get here: Remap makes them FFV's SetVehicle (FfiVehicles).
/// A call returns Core.Next to move on (Core.Blank would run it again next step).
/// </summary>
internal static class FfiSysCalls
{
    private static readonly Dictionary<string, Func<MainCore, int>> Calls = new()
    {
        ["MapEntryRoofControl"] = _ => Core.Next,
        ["屋根(開く)"] = _ => Core.Next,
        ["カヌーの入手"] = _ => Core.Next,
        ["潜水艦潜る"] = _ => Core.Next,
        ["潜水艦さらに潜る"] = _ => Core.Next,
        ["潜水艦浮上"] = _ => Core.Next,
        ["潜水艦さらに浮上"] = _ => Core.Next,
        ["グラデーション非表示"] = _ => Core.Next,
        [FfiPrologue.CallName] = FfiPrologue.Call,
        ["水面固定"] = _ => Core.Next,
        ["水面固定解除"] = _ => Core.Next,
        ["黄色クリスタル点灯"] = FfiCrystals.Earth,
        ["赤色クリスタル点灯"] = FfiCrystals.Fire,
        ["青色クリスタル点灯"] = FfiCrystals.Water,
        ["緑色クリスタル点灯"] = FfiCrystals.Wind,
        ["クラスチェンジ"] = FfiCrystals.ClassChange,
        ["妖精の瓶ショップ"] = FfiCaravan.Bottle,
        ["キャラバンショップ"] = FfiCaravan.Tonics,
        ["展望台を覗く"] = FfiObservatory.Call,
        ["エンディングメッセージ"] = FfiEnding.Epilogue,
        ["スタッフロールテキスト生成"] = FfiEnding.CreateText,
        ["スタッフロールメッセージ"] = FfiEnding.Message,
        [FfiSceneSkip.Call] = FfiSceneSkip.Mark,
    };

    private static readonly List<External.Instruction> Keep = new();   // our delegates stay alive
    private static bool _done;
    private static readonly HashSet<string> _seen = new();

    // a system call named in an FFI script (FfiScripts.Remap, before Ensure runs): one we don't do yet gets a
    // stand-in that logs and moves on, so no script waits on a missing call
    internal static void Seen(string name) => _seen.Add(name);
    private static readonly HashSet<string> _standIns = new();
    internal static bool StandIn(string name) => _standIns.Contains(name);
    private static readonly HashSet<string> _logged = new();
    private static int Missing(string name)
    {
        if (_logged.Add(name)) Plugin.L.LogWarning($"[SCRIPTS] FFI system call '{name}' not done yet: skipped");
        return Core.Next;
    }

    // every frame until the table exists (FfiMaps.Tick)
    internal static void Ensure()
    {
        if (_done) return;
        try
        {
            var table = Last.Interpreter.Instructions.SystemCall.Current.SystemCallTable;
            if (table == null || table.Count == 0) return;
            int n = 0;
            foreach (var (name, call) in FfiSummoner.Calls()) Calls[name] = call;
            foreach (var name in _seen)
                if (!Calls.ContainsKey(name)) { string nm0 = name; Calls[name] = _ => Missing(nm0); _standIns.Add(name); }
            foreach (var (name, call) in Calls)
            {
                if (table.ContainsKey(name)) { _standIns.Remove(name); continue; }   // the game's or the opening's own
                var f = call;
                string nm = name;
                External.Instruction ins = (Func<MainCore, int>)(mc =>
                {
                    try { return f(mc); }
                    catch (Exception e) { Plugin.L.LogError($"[SCRIPTS] system call {nm} failed: {e.Message}"); return Core.Next; }
                });
                Keep.Add(ins);
                table.Add(name, ins);
                n++;
            }
            _done = true;
            Plugin.L.LogInfo($"[SCRIPTS] FFI system calls added: {n}");
        }
        catch (Exception e) { Plugin.L.LogError("[SCRIPTS] system calls: " + e.Message); _done = true; }
    }
}
