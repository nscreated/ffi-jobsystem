using System;
using BepInEx.Configuration;
using HarmonyLib;
using Last.Map;

namespace FFV.FF1Mod;

// Recon (FFI opening), switch [Recon] Scripts = Off | Log. Log only, never save:
//   S1 every script start: EventActionScript.RunScript(name, startChangeState, endChangeState),
//      EventProcedure.EventRunScript(name, callbacks), Integrator.ChangeScript(name, tbr).
//   S2 once a second while the field runs: SystemCallTable size (when it fills; FFI names present?).
internal static class ScriptProbe
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode != null && Mode.Value == "Log";

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "Scripts", "Off",
            new ConfigDescription("Log = log every event script start and the system-call table. Test only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try
        {
            var h = new Harmony(Plugin.Guid + ".scriptprobe");
            void P(Type t, string name, Type[] args, string pre, string post = null)
            {
                var m = AccessTools.Method(t, name, args);
                if (m == null) { L($"no method {t.Name}.{name}"); return; }
                h.Patch(m, prefix: new HarmonyMethod(typeof(ScriptProbe), pre), postfix: post == null ? null : new HarmonyMethod(typeof(ScriptProbe), post));
            }
            P(typeof(EventActionScript), nameof(EventActionScript.RunScript), new[] { typeof(string), typeof(bool), typeof(bool) }, nameof(RunPre), nameof(RunPost));
            P(typeof(EventProcedure), nameof(EventProcedure.EventRunScript), new[] { typeof(string), typeof(Last.Interpreter.ICallbacks) }, nameof(EventRunPre));
            P(typeof(Last.Interpreter.Integrator), nameof(Last.Interpreter.Integrator.ChangeScript), new[] { typeof(string), typeof(bool) }, nameof(ChangePre));
            P(typeof(MapModel), nameof(MapModel.GetScript), new[] { typeof(string) }, nameof(GetPre));
            P(typeof(MapAssetData), nameof(MapAssetData.GetScript), new[] { typeof(string) }, nameof(GetPre));
            foreach (var m in typeof(Last.Management.AudioManager).GetMethods())
                if (m.Name == "RequestLoadBGMAsset") h.Patch(m, prefix: new HarmonyMethod(typeof(ScriptProbe), nameof(LoadBgmPre)));
                else if (m.Name == "PlayBgm" || m.Name == "PlaySe")
                    h.Patch(m, prefix: new HarmonyMethod(typeof(ScriptProbe), m.Name == "PlayBgm" ? nameof(BgmPre) : nameof(SePre)));
            L("hooks ready");
        }
        catch (Exception e) { Plugin.L.LogError("[SCRIPT?] " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[SCRIPT?] " + s);
    private static int Map() { try { return Last.Management.UserDataManager.Instance()?.CurrentMapId ?? -1; } catch { return -1; } }

    private static void RunPre(EventActionScript __instance, string scriptName, bool startChangeState, bool endChangeState)
        => L($"RunScript '{scriptName}' field='{__instance?.scriptName}' start={startChangeState} end={endChangeState} map={Map()} table={Table()}");
    private static void RunPost(EventActionScript __instance, bool __result)
        => L($"RunScript done field='{__instance?.scriptName}' result={__result}");
    private static void EventRunPre(string scriptName) => L($"EventRunScript {scriptName} map={Map()} table={Table()}");
    private static void BgmPre(int soundId) => L($"PlayBgm {soundId} map={Map()}");
    private static void LoadBgmPre(int soundId) => L($"RequestLoadBGMAsset {soundId} map={Map()}");
    private static void SePre(int soundId) => L($"PlaySe {soundId}");
    private static void GetPre(string scriptName) => L($"GetScript {scriptName} map={Map()}");
    private static void ChangePre(string scriptName, bool tbr) => L($"ChangeScript {scriptName} tbr={tbr} map={Map()}");

    private static string Table()
    {
        try
        {
            var t = Last.Interpreter.Instructions.SystemCall.Current.SystemCallTable;
            if (t == null) return "null";
            return $"{t.Count} (ffi opening msg: {t.ContainsKey("オープニングメッセージ - １")})";
        }
        catch (Exception e) { return "? " + e.Message; }
    }
}
