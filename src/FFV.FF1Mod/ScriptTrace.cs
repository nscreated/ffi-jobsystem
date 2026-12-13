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
        // the field's vehicle handling (boarding, landing): calls and results
        int f = 0;
        foreach (var m in typeof(Last.Map.FieldController).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
        {
            if (!(m.Name.Contains("Transport") || m.Name.Contains("Boarding") || m.Name.Contains("Land") || m.Name.Contains("Vehicle"))) continue;
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_") || m.IsGenericMethod) continue;
            // Il2Cpp Nullable arguments break Harmony's native->managed trampoline (TransportationEnabled)
            if (m.GetParameters().Any(q => q.ParameterType.IsGenericType && q.ParameterType.Name.StartsWith("Nullable"))) continue;
            // nor do generic results: GetCombineLandingGroupMappingData (List) threw, and a script's Route with it
            if (m.ReturnType.IsGenericType) continue;
            try { h.Patch(m, postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(Field))); f++; } catch { }
        }
        foreach (var m in typeof(Last.Map.InteractiveTargetObserver).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
        {
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_") || m.IsGenericMethod) continue;
            try { h.Patch(m, postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(Field))); f++; } catch { }
        }
        h.Patch(AccessTools.Method(typeof(Last.Map.InteractiveTargetObserver), "IsExistLockInteractiveTarget"), postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(Lock)));
        // a puppet's track, entity and entry (PuppetCoreEntry throws ErrorFactorBase while the track's core is not
        // asleep: its last puppet still running, e.g. a Route that cannot finish)
        try { h.Patch(AccessTools.Method(typeof(Last.Interpreter.Integrator), "PuppetCoreEntry"), prefix: new HarmonyMethod(typeof(ScriptTrace), nameof(Puppet))); }
        catch (Exception e) { Plugin.L.LogWarning("[SCRIPTS] trace: PuppetCoreEntry not traced: " + e.Message); }
        foreach (var cl in typeof(Last.Map.FieldController).GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            if ((cl.Name == "CanLand" || cl.Name == "BoardingTransportationAction" || cl.Name == "IsDuplicateCollisionEntityForLanding") && cl.ReturnType == typeof(bool))
                try { h.Patch(cl, postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(BoolResult))); } catch { }
        var cal = AccessTools.Method(typeof(Last.Map.MapAttribute), "GetCellAttribute");
        if (cal != null) try { h.Patch(cal, postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(CellAttr))); } catch { }
        foreach (var bn in new[] { "CanPlayerInteractToEntityPosition", "IsMovingDestPositionSymbol", "IsAcceptActionDirection", "IsFront" })
            h.Patch(AccessTools.Method(typeof(Last.Map.InteractiveTargetObserver), bn), postfix: new HarmonyMethod(typeof(ScriptTrace), nameof(BoolResult)));
        Plugin.L.LogInfo($"[SCRIPTS] trace: {f} field vehicle methods");
        var rs = AccessTools.Method(typeof(Integrator), "ReserveScript");
        if (rs != null) h.Patch(rs, prefix: new HarmonyMethod(typeof(ScriptTrace), nameof(Reserve)));
        Plugin.L.LogInfo("[SCRIPTS] trace on");
    }

    private static void Reserve(Integrator __instance, string name)
    {
        string was = __instance?.reservedScript ?? "";
        Plugin.L.LogInfo($"[SCRIPTS] trace: ReserveScript '{name}' (reserved now '{was}', hooked {(__instance?.hooked == null ? "no" : $"'{__instance.hooked.name}'")}, script '{__instance?._scriptName_k__BackingField}')");
    }

    private static float _fieldAt;
    private static string _fieldLast = "";
    private static bool _lockLast;
    private static void Puppet(int trackID, int entityID, int entry) =>
        Plugin.L.LogInfo($"[SCRIPTS] trace: puppet track {trackID} entity {entityID} entry {entry}");

    private static void Lock(bool __result)
    {
        if (__result == _lockLast) return;
        _lockLast = __result;
        Plugin.L.LogInfo($"[SCRIPTS] field: IsExistLockInteractiveTarget -> {__result}");
    }

    private static readonly System.Collections.Generic.Dictionary<string, bool> _boolLast = new();
    private static void BoolResult(System.Reflection.MethodBase __originalMethod, bool __result)
    {
        if (__originalMethod.Name == "CanLand" || __originalMethod.Name == "BoardingTransportationAction")
        {
            string line = $"{__originalMethod.Name} -> {__result} (last cell read: {_attrLast})";
            if (line != _landLast) { _landLast = line; Plugin.L.LogInfo($"[SCRIPTS] field: {line}"); }
            return;
        }
        if (_boolLast.TryGetValue(__originalMethod.Name, out bool was) && was == __result) return;
        _boolLast[__originalMethod.Name] = __result;
        Plugin.L.LogInfo($"[SCRIPTS] field: {__originalMethod.Name} -> {__result}");
    }

    private static string _attrLast = "", _landLast = "";
    private static void CellAttr(UnityEngine.Vector3 cellPos, int __result)
    {
        string line = $"GetCellAttribute({cellPos.x}, {cellPos.y}) -> {__result}";
        if (line == _attrLast) return;
        _attrLast = line;
        Plugin.L.LogInfo($"[SCRIPTS] field: {line}");
    }

    private static void Field(System.Reflection.MethodBase __originalMethod, object[] __args)
    {
        string line = __originalMethod.Name + "(" + string.Join(",", __args ?? Array.Empty<object>()) + ")";
        if (line == _fieldLast && UnityEngine.Time.unscaledTime - _fieldAt < 2f) return;   // per-frame repeats
        _fieldLast = line; _fieldAt = UnityEngine.Time.unscaledTime;
        Plugin.L.LogInfo($"[SCRIPTS] field: {line}");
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
