using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Last.Interpreter;
using Last.Interpreter.Instructions;

namespace FFV.FF1Mod;

// Test only (AutoTest RunScript): logs the script instructions that tend to stop a script (puppets, battles),
// with their operands and what they returned, so a script that ends early shows where.
internal static class ScriptTrace
{
    internal static void Patch()
    {
        var h = new Harmony(Plugin.Guid + ".scripttrace");
        // every instruction: the static int (Core / MainCore) methods of the instruction classes
        var types = new List<Type> { typeof(Internal), typeof(Message), typeof(Audio) };
        foreach (var root in new[] { typeof(External), typeof(Internal) })
            types.AddRange(root.GetNestedTypes(System.Reflection.BindingFlags.Public).Where(x => x.Name != "BattleAI"));
        int n = 0;
        foreach (var t in types)
            foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly))
            {
                var ps = m.GetParameters();
                if (m.ReturnType != typeof(int) || ps.Length != 1 || !typeof(Core).IsAssignableFrom(ps[0].ParameterType)) continue;
                try { h.Patch(m, postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(Post))); n++; }
                catch (Exception e) { Plugin.L.LogWarning($"[SCRIPTS] trace: {t.Name}.{m.Name} not traced ({e.Message})"); }
            }
        Plugin.L.LogInfo($"[SCRIPTS] trace: {n} instructions");
        var rs = AccessTools.Method(typeof(Integrator), "ReserveScript");
        if (rs != null) h.Patch(rs, prefix: new HarmonyMethod(typeof(ScriptTrace), nameof(Reserve)));
        Plugin.L.LogInfo("[SCRIPTS] trace on");
    }

    private static void Reserve(Integrator __instance, string name)
    {
        string was = __instance?.reservedScript ?? "";
        Plugin.L.LogInfo($"[SCRIPTS] trace: ReserveScript '{name}' (reserved now '{was}', hooked {(__instance?.hooked == null ? "no" : $"'{__instance.hooked.name}'")}, script '{__instance?._scriptName_k__BackingField}')");
    }

    private static void Post(object[] __args, int __result, System.Reflection.MethodBase __originalMethod)
    {
        if (__result == 1) return;   // still waiting (the same instruction runs again next frame)
        try
        {
            var mc = __args.Length > 0 ? __args[0] as Core : null;
            var ins = mc?.currentInstruction;
            var iv = ins?.operands?.iValues;
            string ops = iv == null ? "" : string.Join(",", iv);
            var sv = ins?.operands?.sValues;
            if (sv != null) foreach (var x in sv) if (!string.IsNullOrEmpty(x)) ops += $" '{x}'";
            Plugin.L.LogInfo($"[SCRIPTS] trace: {__originalMethod.Name}({ops}) pc={mc?.pc} -> {__result}");
        }
        catch (Exception e) { Plugin.L.LogInfo($"[SCRIPTS] trace: {__originalMethod.Name} -> {__result} ({e.Message})"); }
    }
}
