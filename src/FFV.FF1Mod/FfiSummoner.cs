using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Last.Interpreter;

namespace FFV.FF1Mod;

/// <summary>
/// The summon seller in FFI's churches (user design, 2026-12-13): a scripted person instead of a plain
/// shopkeeper. The first time the party talks to him (any church; ScenarioFlag3 230):
///   Summoner: "God? I don't know about any of that..." / the priest spins around to face him, indignant:
///   "God is no petty weapon of war!" / Summoner: "Sure sure Father don't get your beard in a twist." / the shop.
/// Every later talk: "Come to meet my friends?", then the shop.
/// FfiMaps.Sellers makes the seller a person (object type 6) with script row ScriptBase + its shop group, and
/// keeps the priest's entity (tools/maps/gen.py writes it as ffv_priest_entity); FfiMaps then packages Script()
/// for that map. The shop is FFV's own (SystemCall.Current.OpenShopCommon, as FfiCaravan), opened by a system
/// call named for the shop group.
/// </summary>
internal static class FfiSummoner
{
    internal const int MetFlag = 230;          // ScenarioFlag3 230: free (FFI's 64-223, milestones 224-228)
    private const int ScriptBase = 19000;      // script rows 19000 + shop group (1601+): above FFI's 10000 + id
    private const string CallPrefix = "ffv_summon_shop_";

    internal static readonly (string Key, string Speaker, string Text)[] Lines =
    {
        ("MSG_FF1_SUMMONER_01", "Summoner", "God? I don't know about any of that. I deal in different spirits. These ones can melt your enemies' faces. Bet you've never seen God do that."),
        ("MSG_FF1_SUMMONER_02", "Priest", "God is no petty weapon of war!"),
        ("MSG_FF1_SUMMONER_03", "Summoner", "Sure sure Father don't get your beard in a twist."),
        ("MSG_FF1_SUMMONER_04", "Summoner", "Come to meet my friends?"),
    };

    internal static string ScriptName(int group) => $"sc_ffv_summoner_{group}";
    internal static int Row(int group) => ScriptBase + group;
    internal static IEnumerable<int> Groups => FfiMapRows.Sellers.Where(s => s.Kind == "summon")
        .Select(s => (int)Prop(JsonNode.Parse(s.Json)!, "product_group_id")!["value"]!).Distinct();

    // script rows (id, name), next to FFI's (FfiScripts.AddRows)
    internal static int AddRows(Il2CppSystem.Collections.Generic.Dictionary<int, Last.Data.Master.Script> scripts)
    {
        int n = 0;
        foreach (int g in Groups)
            if (!scripts.ContainsKey(Row(g))) { scripts[Row(g)] = new Last.Data.Master.Script($"{Row(g)},{ScriptName(g)}"); n++; }
        return n;
    }

    // the system calls that open each summon shop (FfiSysCalls adds them to FFV's table)
    internal static IEnumerable<(string, Func<MainCore, int>)> Calls()
    {
        foreach (int g in Groups) { int gg = g; yield return (CallPrefix + g, _ => Shop(gg)); }
    }

    private static bool _open;
    private static int Shop(int group)
    {
        try
        {
            bool first = !_open;
            if (first) Plugin.L.LogInfo($"[SUMMONER] shop {group} opens");
            _open = true;
            int r = Last.Interpreter.Instructions.SystemCall.Current.OpenShopCommon(group, first);
            if (r == Core.Blank) return r;
            _open = false;
            Plugin.L.LogInfo($"[SUMMONER] shop {group} closed");
            return r;
        }
        catch (Exception e) { _open = false; Plugin.L.LogError("[SUMMONER] " + e); return Core.Next; }
    }

    // the seller object (FfiMaps.Sellers): a person who runs our script; the priest's entity comes back
    internal static int Person(JsonNode o, out int priest)
    {
        priest = 0;
        if (o["properties"] is JsonArray props)
            for (int i = props.Count - 1; i >= 0; i--)
                if ((string?)props[i]?["name"] == "ffv_priest_entity") { priest = (int)props[i]!["value"]!; props.RemoveAt(i); }
        int group = (int)Prop(o, "product_group_id")!["value"]!;
        Prop(o, "object_type")!["value"] = 6;
        Prop(o, "script_id")!["value"] = Row(group);
        return group;
    }

    // the scene, for a summoner (entity me) beside a priest (entity priest) selling shop group
    internal static string Script(int group, int me, int priest)
    {
        var mn = new JsonArray();
        var labels = new List<(string Label, int At)>();
        int Ins(string op, int type = 1, string label = "", int[]? iv = null, string[]? sv = null, double[]? rv = null)
        {
            var i = new JsonArray(); var r = new JsonArray(); var s = new JsonArray();
            for (int k = 0; k < 8; k++)
            {
                i.Add(iv != null && k < iv.Length ? iv[k] : 0);
                r.Add(rv != null && k < rv.Length ? rv[k] : 0.0);
                s.Add(sv != null && k < sv.Length ? sv[k] : "");
            }
            if (label.Length > 0) labels.Add((label, mn.Count));
            mn.Add(new JsonObject
            {
                ["label"] = label, ["mnemonic"] = op, ["type"] = type, ["comment"] = "ffv.ff1mod summoner",
                ["operands"] = new JsonObject { ["iValues"] = i, ["rValues"] = r, ["sValues"] = s },
            });
            return mn.Count - 1;
        }
        void Set(int at, int k, int v) => mn[at]!["operands"]!["iValues"]![k] = v;
        string[] Flag = { "ScenarioFlag3", "＝", "imm" };

        // Main: face the party; first meeting or not
        Ins("Nop", label: "Main");
        int face = Ins("SetPuppet", iv: new[] { 0, me, 0 });
        Ins("ExecPuppet");
        int branch = Ins("Branch", iv: new[] { MetFlag, 1, 0 }, sv: Flag);
        Ins("Msg", sv: new[] { Lines[0].Key });
        int spin = Ins("SetPuppet", iv: new[] { 0, priest, 0 });
        Ins("ExecPuppet");
        Ins("Msg", sv: new[] { Lines[1].Key });
        Ins("Msg", sv: new[] { Lines[2].Key });
        int back = Ins("SetPuppet", iv: new[] { 0, priest, 0 });
        Ins("ExecPuppet");
        Ins("SetFlag", iv: new[] { MetFlag }, sv: new[] { "ScenarioFlag3" });
        int jump = Ins("Jump");
        int later = Ins("Nop", label: "again");
        Ins("Msg", sv: new[] { Lines[3].Key });
        int shop = Ins("Nop", label: "shop");
        Ins("SysCall", sv: new[] { CallPrefix + group });
        Ins("Exit");
        int mainCount = mn.Count;
        // puppet routines
        int facePlayer = Ins("Nop", 2, "face_party");
        Ins("Orient", 2, iv: new[] { -1001 });
        Ins("Exit", 2);
        int spinTurn = Ins("Nop", 2, "priest_spins");
        foreach (int d in new[] { 1, 2, 3, 0, 1 })
        {
            Ins("LookAt", 2, iv: new[] { d });
            Ins("Wait", 2, rv: new[] { 0.08 });
        }
        Ins("Orient", 2, iv: new[] { me });
        Ins("Exit", 2);
        int turnBack = Ins("Nop", 2, "priest_back");
        Ins("Orient", 2, iv: new[] { -1001 });
        Ins("Exit", 2);
        Set(face, 2, facePlayer); Set(spin, 2, spinTurn); Set(back, 2, turnBack);
        Set(branch, 2, later); Set(jump, 0, shop);

        var segments = new JsonArray(new JsonObject { ["Label"] = "Main", ["EntryPoint"] = 0, ["Count"] = mainCount });
        var puppets = labels.Where(l => l.At >= mainCount).ToList();
        for (int k = 0; k < puppets.Count; k++)
        {
            int end = k + 1 < puppets.Count ? puppets[k + 1].At : mn.Count;
            segments.Add(new JsonObject { ["Label"] = puppets[k].Label, ["EntryPoint"] = puppets[k].At, ["Count"] = end - puppets[k].At });
        }
        return new JsonObject { ["Mnemonics"] = mn, ["Segments"] = segments, ["Animations"] = new JsonArray() }.ToJsonString();
    }

    // the lines and their speakers, into FFV's dictionaries (FfiMaps' message tick, FfiSpeakers)
    internal static void Messages(Il2CppSystem.Collections.Generic.Dictionary<string, string> dict)
    {
        foreach (var (k, _, t) in Lines) if (!dict.ContainsKey(k)) dict[k] = t;
    }

    private static JsonNode? Prop(JsonNode obj, string name)
    {
        if (obj["properties"] is JsonArray props)
            foreach (var p in props)
                if ((string?)p?["name"] == name) return p;
        return null;
    }
}
