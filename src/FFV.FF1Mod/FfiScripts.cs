using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Last.Data.Master;
using Last.Management;

namespace FFV.FF1Mod;

// FFI's event scripts that already work in FFV with our ids (Phase 5.3 inns; the rest wait for 6.3). A script
// runs when FfiMaps keeps it in its package (FfiMaps.Build) and the person who starts it names script row
// 1000 + FFI's script id (FfiMapRows.Script, FFI's names). Ids in the script become ours:
//   SetGilTag / RemoveGil n   FFI's price group (inns 101-107, churches 201-206) -> 1000 + n (FfiItemRows)
//   ChangeMap m, p            map m -> 1000 + m (FFI's world map 1 -> 1001, WorldMap); points are kept
//   AddTelepoCache a, p, b, q both maps the same way (Exit / Teleport return points)
//   PlayBGM n                 FFI's track -> 1000 + n (FfiMusic, FfiMapRows.Bgms)
//   Msg / MsgFunfare key      FFI's text -> MSG_FF1_* (FfiMaps.Messages)
//   PlaySE / SyncSE n         FFI's own sounds (ff1_se) -> 1000 + n (FfiMapRows.Se); ff0_* sounds share ids
// Allowed: inns (sc_sty_*) and churches (sc_chu_*). Churches no longer revive (FFI's revive runs on FFI-only
// system calls): the priest sells counsel instead (Church): pay the church's price (10 gil, FfiItemRows) and
// hear a random hint of FfiMapRows.ChurchHints (Hint: MessageManager.GetMessage answers
// MSG_FF1_CHURCH_HINT with it).
internal static class FfiScripts
{
    internal const int IdBase = 1000;
    private static readonly Dictionary<int, string> _names = FfiMapRows.Script.ToDictionary(
        l => int.Parse(l.Substring(0, l.IndexOf(','))) - IdBase, l => l.Substring(l.IndexOf(',') + 1));
    private static HashSet<int> _se;

    internal static bool Allowed(string name) => name.StartsWith("sc_sty_") || name.StartsWith("sc_chu_");

    // a person's FFI script id -> our row, or 0 (silent until 6.3)
    internal static int Row(int ffiId) => _names.TryGetValue(ffiId, out var n) && Allowed(n) ? IdBase + ffiId : 0;

    internal static string Remap(string text, string name)
    {
        if (name.StartsWith("sc_chu_")) text = Church(text);
        _se ??= new HashSet<int>(FfiMapRows.Se.Select(l => int.Parse(l.Substring(0, l.IndexOf(','))) - IdBase));
        var js = JsonNode.Parse(text)!;
        foreach (var m in js["Mnemonics"]!.AsArray())
        {
            var iv = m!["operands"]!["iValues"]!.AsArray();
            int I(int k) => (int)iv[k]!;
            switch ((string)m["mnemonic"]!)
            {
                case "SetGilTag": case "RemoveGil": case "PlayBGM":
                    if (I(0) > 0) iv[0] = IdBase + I(0);
                    break;
                case "ChangeMap":
                    iv[0] = IdBase + I(0);
                    break;
                case "AddTelepoCache":
                    iv[0] = IdBase + I(0); iv[2] = IdBase + I(2);
                    break;
                case "Msg": case "MsgFunfare":
                    var sv = m["operands"]!["sValues"]!.AsArray();
                    if ((string)sv[0]! is { Length: > 0 } key) sv[0] = FfiMaps.TextKey(key);
                    break;
                case "PlaySE": case "SyncSE":
                    if (_se.Contains(I(0))) iv[0] = IdBase + I(0);
                    break;
            }
        }
        return js.ToJsonString();
    }

    // a church's script, rebuilt on FFI's: the greeting with the price (SetGilTag: FFI's group, remapped by
    // Remap like an inn's), Yes -> pay -> a hint; No -> a blessing; too little gil -> FFI's inn line
    private const string HintKey = "MSG_FF1_CHURCH_HINT";
    private static string Church(string text)
    {
        var js = JsonNode.Parse(text)!;
        var old = js["Mnemonics"]!.AsArray();
        int group = 0;
        foreach (var m in old)
            if ((string)m!["mnemonic"]! == "SetGilTag") group = (int)m["operands"]!["iValues"]![0]!;
        if (group == 0) return text;
        var mn = new JsonArray();
        // Branch operands: (variable index, value, target)
        void Ins(string op, string label = "", int[] iv = null, string[] sv = null)
        {
            var i = new JsonArray(); var r = new JsonArray(); var str = new JsonArray();
            for (int k = 0; k < 8; k++)
            {
                i.Add(iv != null && k < iv.Length ? iv[k] : 0);
                r.Add(0.0);
                str.Add(sv != null && k < sv.Length ? sv[k] : "");
            }
            mn.Add(new JsonObject
            {
                ["label"] = label, ["mnemonic"] = op, ["type"] = 1, ["comment"] = "ffv.ff1mod church",
                ["operands"] = new JsonObject { ["iValues"] = i, ["rValues"] = r, ["sValues"] = str },
            });
        }
        Ins("Nop", "Main");                                                     // 0
        Ins("SetGilTag", iv: new[] { group });                                  // 1
        Ins("Msg", sv: new[] { "MSG_CHURCH_01" });                              // 2 (Remap: MSG_FF1_CHURCH_01)
        Ins("Select");                                                          // 3
        Ins("Branch", iv: new[] { 0, 0, 7 }, sv: new[] { "MessageSelection", "＝", "imm" });   // 4 Yes -> 7
        Ins("Msg", sv: new[] { "MSG_CHURCH_02" });                              // 5
        Ins("Exit");                                                            // 6
        Ins("Nop", "counsel");                                                  // 7
        Ins("RemoveGil", iv: new[] { group });                                  // 8
        Ins("Branch", iv: new[] { 0, 1, 12 }, sv: new[] { "MapLocalVariable", "＝", "imm" }); // 9 paid -> 12
        Ins("Msg", sv: new[] { "MSG_MAP0A01_04" });                             // 10 not enough gil
        Ins("Exit");                                                            // 11
        Ins("Nop", "hint");                                                     // 12
        Ins("Msg", sv: new[] { "MSG_CHURCH_HINT" });                            // 13
        Ins("Exit");                                                            // 14
        js["Mnemonics"] = mn;
        js["Segments"] = new JsonArray(new JsonObject { ["Label"] = "Main", ["EntryPoint"] = 0, ["Count"] = mn.Count });
        return js.ToJsonString();
    }

    // the hint shown now: each new showing (more than 3 s after the last ask) picks a random hint, never the
    // one just given
    private static int _hint = -1;
    private static readonly Random _rng = new();
    private static float _lastAsk = -10f;
    internal static void Patch()
    {
        try
        {
            var h = new HarmonyLib.Harmony(Plugin.Guid + ".church");
            var get = HarmonyLib.AccessTools.Method(typeof(MessageManager), nameof(MessageManager.GetMessage), new[] { typeof(string), typeof(bool) });
            h.Patch(get, postfix: new HarmonyLib.HarmonyMethod(typeof(FfiScripts), nameof(GetMessagePost)));
        }
        catch (Exception e) { Plugin.L.LogError("[MAPS] church hint patch failed: " + e); }
    }

    private static void GetMessagePost(string key, ref string __result)
    {
        if (key != HintKey || FfiMapRows.ChurchHints.Length == 0) return;
        float now = UnityEngine.Time.unscaledTime;
        bool next = _hint < 0 || now - _lastAsk > 3f;      // the game asks for a script's text several times
        int n = FfiMapRows.ChurchHints.Length;
        if (_hint < 0) _hint = _rng.Next(n);
        else if (next && n > 1) _hint = (_hint + 1 + _rng.Next(n - 1)) % n;   // any other hint
        _lastAsk = now;
        __result = FfiMapRows.ChurchHints[_hint];
        if (next) Plugin.L.LogInfo($"[MAPS] church hint {_hint + 1}/{FfiMapRows.ChurchHints.Length}");
    }

    // script rows (names) and FFI's own sounds; never over FFV's rows
    internal static void AddRows()
    {
        var mm = MasterManager.Instance;
        var scripts = mm.GetList<Script>();
        var se = mm.GetList<SeAsset>();
        int n = 0, s = 0;
        foreach (var l in FfiMapRows.Script)
        {
            int id = int.Parse(l.Substring(0, l.IndexOf(',')));
            if (!scripts.ContainsKey(id)) { scripts[id] = new Script(l); n++; }
        }
        foreach (var l in FfiMapRows.Se)
        {
            int id = int.Parse(l.Substring(0, l.IndexOf(',')));
            if (!se.ContainsKey(id)) { se[id] = new SeAsset(l); s++; }
        }
        Plugin.L.LogInfo($"[MAPS] {n} script rows, {s} sound rows (1000 + FFI's)");
    }
}
