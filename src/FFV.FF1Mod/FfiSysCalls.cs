using System;
using System.Collections.Generic;
using Last.Interpreter;
using Last.Interpreter.Instructions;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's own system calls in its event scripts (FFI code, not FFV's), added to FFV's SystemCallTable under FFI's
/// names, as Opening does for the opening's (docs/PLAN-PHASE6.md). Each does the nearest FFV thing:
///   MapEntryRoofControl  a map's entry script (155 uses): FFI shows a town's roofs from outside and hides them
///                        inside; FFV draws FFI's maps with their roof layers as they are, so nothing to do.
///   屋根(開く) (roof open) a door's script: the same.
/// A call returns Core.Next to move on (Core.Blank would run it again next step).
/// </summary>
internal static class FfiSysCalls
{
    private static readonly Dictionary<string, Func<MainCore, int>> Calls = new()
    {
        ["MapEntryRoofControl"] = _ => Core.Next,
        ["屋根(開く)"] = _ => Core.Next,
    };

    private static readonly List<External.Instruction> Keep = new();   // our delegates stay alive
    private static bool _done;

    // every frame until the table exists (FfiMaps.Tick)
    internal static void Ensure()
    {
        if (_done) return;
        try
        {
            var table = Last.Interpreter.Instructions.SystemCall.Current.SystemCallTable;
            if (table == null || table.Count == 0) return;
            int n = 0;
            foreach (var (name, call) in Calls)
            {
                if (table.ContainsKey(name)) continue;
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
