using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Data.Master;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// FFI monsters added to FFV (switch [Monsters] Ffi = Off | On, default On). Nothing of FFV's is replaced:
// every row has a new id. Data comes from BepInEx/ff1-cache/monsters/ (tools/monsters/gen.py):
//   rows/<table>.csv   master rows in FFV's format -> MasterManager lists (monster 1001+, party 1001+,
//                      monster_asset 1001+, monster_ai_script 1001+, ability 3001+, content 5001+,
//                      attribute/condition/species groups, function groups, FFI's world encounters:
//                      encount_area_grid 6 (numbers 600..) -> encount_area 1001+ -> monster_set 1001+; map 1001 uses it)
//   messages.tsv       monster / ability names -> MessageManager's message dictionary
//   ai/<name>.json     AI scripts -> TextAssets under the "monster_ai" path group (as FFV's own)
//   sprites/*.bundle   FFI's own monster sprite bundles (mn_ff1_NNN; copied by the extractor) -> each
//                      sprite at Assets/GameAssets/Serial/Res/Battle/Monster/MN_FF1_NNN/MN_FF1_NNN_C00
//                      under path group mn_ff1_NNN, key MN_FF1_NNN_C00 (FFV's own layout, recon M1).
// Assets are put back into ResourceManager.completeAssetDic whenever FFV unloads them.
internal sealed class FfiMonsters : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    internal static bool On => Mode != null && Mode.Value == "On";
    internal static bool Ready { get; private set; }

    private const string AiRoot = "Assets/GameAssets/Serial/Res/Battle/MonsterAI/";
    internal static string Dir => Path.Combine(CacheSprites.CacheRoot, "monsters");

    private bool _rows, _messages, _assets, _failed;
    private float _next;
    private readonly Dictionary<string, UnityEngine.Object> _ours = new();
    private readonly List<AssetBundle> _bundles = new();

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Monsters", "Ffi", "On",
            new ConfigDescription("On = add FFI's monsters (new ids, FFV's own untouched); needs ff1-cache/monsters.",
                new AcceptableValueList<string>("Off", "On")));
        if (!On) return;
        if (!Directory.Exists(Dir)) { Plugin.L.LogWarning($"[MONSTERS] missing {Dir} (run tools/monsters/gen.py and the extractor)"); return; }
        try { IL2CPPChainloader.AddUnityComponent<FfiMonsters>(); }
        catch (Exception e) { Plugin.L.LogError("[MONSTERS] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo("[MONSTERS] " + s);

    public void Update()
    {
        if (_failed || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        try
        {
            if (!_rows) _rows = Rows();
            if (!_messages) _messages = Messages();
            if (!_assets) _assets = Assets();
            Ready = _rows && _messages && _assets;
            if (_assets) Restore();
            FfiBattleBg.Ensure();
            FfiSpellEffects.Ensure();
        }
        catch (Exception e)
        {
            Plugin.L.LogError("[MONSTERS] " + e);
            _failed = true;
        }
    }

    // ---- master rows ----
    private bool Rows()
    {
        var mm = MasterManager.Instance;
        if (mm == null) return false;
        var mon = mm.GetList<Monster>();
        if (mon == null || mon.Count == 0) return false;
        int n = 0;
        n += Add("monster", mm.GetList<Monster>(), l => new Monster(l));
        n += Add("monster_asset", mm.GetList<MonsterAsset>(), l => new MonsterAsset(l));
        n += Add("monster_ai_script", mm.GetList<MonsterAiScript>(), l => new MonsterAiScript(l));
        n += Add("monster_party", mm.GetList<MonsterParty>(), l => new MonsterParty(FfiBattleBg.PartyRow(FfiMusic.PartyRow(l))));
        n += Add("ability", mm.GetList<Ability>(), l => new Ability(l));
        n += Add("content", mm.GetList<Content>(), l => new Content(l));
        n += Add("attribute_group", mm.GetList<AttributeGroup>(), l => new AttributeGroup(l));
        n += Add("condition_group", mm.GetList<ConditionGroup>(), l => new ConditionGroup(l));
        n += Add("species_group", mm.GetList<SpeciesGroup>(), l => new SpeciesGroup(l));
        n += Add("function_group", mm.GetList<FunctionGroup>(), l => new FunctionGroup(l));
        // Control lists of the monsters that teach Blue Magic (Attack + their Blue spells; FfiBlueMagic)
        n += Add("command", mm.GetList<Command>(), l => new Command(l));
        n += Add("command_group", mm.GetList<CommandGroup>(), l => new CommandGroup(l));
        n += Add("monster_set", mm.GetList<MonsterSet>(), l => new MonsterSet(l));
        n += Add("encount_area", mm.GetList<EncountArea>(), l => new EncountArea(l));
        n += Add("encount_area_grid", mm.GetList<EncountAreaGrid>(), l => new EncountAreaGrid(l));
        var mp = mm.GetData<MonsterParty>(1001);
        L($"monster_party 1001 battle bgm {(mp == null ? -1 : mp.BattleBgmAssetId)}");
        var g = mm.GetData<Monster>(1001);
        L($"rows added: {n}; check monster 1001 = {(g == null ? "MISSING" : $"{g.MesIdName} hp {g.Hp} asset {g.MonsterAssetId} ai {g.ScriptId}")}");
        return true;
    }

    private static int Add<T>(string table, Il2CppSystem.Collections.Generic.Dictionary<int, T> list, Func<string, T> make) where T : MasterBase
    {
        string file = Path.Combine(Dir, "rows", table + ".csv");
        if (!File.Exists(file) || list == null) return 0;
        int n = 0, clash = 0;
        bool header = true;
        foreach (var line in File.ReadLines(file))
        {
            if (header) { header = false; continue; }
            if (string.IsNullOrWhiteSpace(line)) continue;
            int id = int.Parse(line.Substring(0, line.IndexOf(',')));
            if (list.ContainsKey(id))
            {
                // never overwrite FFV's own rows; a re-run after a reload finds ours already there
                clash++;
                continue;
            }
            list[id] = make(line);
            n++;
        }
        L($"{table}: +{n}{(clash > 0 ? $" ({clash} ids already present, left alone)" : "")}");
        return n;
    }

    // ---- names ----
    private bool Messages()
    {
        var mg = MessageManager.Instance;
        var dict = mg?.GetMessageDictionary();
        if (dict == null || dict.Count == 0) return false;
        int n = 0;
        foreach (var line in File.ReadLines(Path.Combine(Dir, "messages.tsv")))
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0) continue;
            string k = line.Substring(0, tab), v = line.Substring(tab + 1);
            dict[k] = v;
            n++;
        }
        L($"messages: +{n}; check MSG_MON_NAME_FF1_1 = '{mg.GetMessage("MSG_MON_NAME_FF1_1")}'");
        return true;
    }

    // ---- sprites + AI scripts ----
    private bool Assets()
    {
        var rm = ResourceManager.Instance;
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
        if (rm?.completeAssetDic == null || pm == null || pm.Count == 0 || !pm.ContainsKey("monster_ai")) return false;

        // AI scripts
        var aiGroup = pm["monster_ai"];
        int ai = 0;
        foreach (var f in Directory.GetFiles(Path.Combine(Dir, "ai"), "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(f), address = AiRoot + name;
            var t = new TextAsset(File.ReadAllText(f)) { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (!aiGroup.ContainsKey(name)) aiGroup.Add(name, address);
            _ours[address] = t;
            ai++;
        }

        // sprites from FFI's bundles
        int sprites = 0, groups = 0;
        string sdir = Path.Combine(Dir, "sprites");
        if (Directory.Exists(sdir))
            foreach (var f in Directory.GetFiles(sdir, "*.bundle"))
            {
                var b = AssetBundle.LoadFromFile(f);
                if (b == null) { Plugin.L.LogWarning($"[MONSTERS] could not open {f}"); continue; }
                _bundles.Add(b);
                foreach (var asset in b.GetAllAssetNames())
                {
                    if (!asset.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                    var o = b.LoadAsset(asset, Il2CppInterop.Runtime.Il2CppType.Of<Sprite>());
                    if (o == null) continue;
                    var sp = o.Cast<Sprite>();
                    sp.hideFlags = HideFlags.HideAndDontSave;
                    // asset names come back lower-case; FFV's addresses use upper-case folder/file names
                    string file = Path.GetFileNameWithoutExtension(asset).ToUpperInvariant().Replace("_SHADOW", "_Shadow");
                    string folder = Path.GetFileName(Path.GetDirectoryName(asset)!).ToUpperInvariant();
                    string group = folder.ToLowerInvariant();
                    string address = $"Assets/GameAssets/Serial/Res/Battle/Monster/{folder}/{file}";
                    if (!pm.ContainsKey(group)) { pm.Add(group, new Il2CppSystem.Collections.Generic.Dictionary<string, string>()); groups++; }
                    if (!pm[group].ContainsKey(file)) pm[group].Add(file, address);
                    _ours[address] = sp;
                    sprites++;
                }
            }
        else Plugin.L.LogWarning($"[MONSTERS] missing {sdir}: FFI monsters will have no sprites");
        L($"assets: {ai} AI scripts, {sprites} sprites in {groups} new path groups");
        Restore();
        return true;
    }

    private readonly AssetWatch _watch = new();
    private void Restore()
    {
        var d = ResourceManager.Instance?.completeAssetDic;
        if (d == null || !_watch.Changed(d, _ours.Count)) return;
        foreach (var kv in _ours)
        {
            if (d.ContainsKey(kv.Key))
            {
                if (d[kv.Key] != null && d[kv.Key].Pointer == kv.Value.Pointer) continue;
                d.Remove(kv.Key);
            }
            d.Add(kv.Key, kv.Value);
        }
        _watch.Checked(d, _ours.Count);
    }
}
