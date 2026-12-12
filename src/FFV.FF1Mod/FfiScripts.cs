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
// Allowed: inns (sc_sty_*). Churches (sc_chu_*) call FFI-only system calls (教会：…) and wait.
internal static class FfiScripts
{
    internal const int IdBase = 1000;
    private static readonly Dictionary<int, string> _names = FfiMapRows.Script.ToDictionary(
        l => int.Parse(l.Substring(0, l.IndexOf(','))) - IdBase, l => l.Substring(l.IndexOf(',') + 1));
    private static HashSet<int> _se;

    internal static bool Allowed(string name) => name.StartsWith("sc_sty_");

    // a person's FFI script id -> our row, or 0 (silent until 6.3)
    internal static int Row(int ffiId) => _names.TryGetValue(ffiId, out var n) && Allowed(n) ? IdBase + ffiId : 0;

    internal static string Remap(string text)
    {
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
