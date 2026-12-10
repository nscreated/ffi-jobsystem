using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Last.Management;
using UnityEngine;

namespace FFV.FF1Mod;

// Recon (FFI world map), switch [Recon] WorldMap = Off | Log. Log only:
//   W1 at start: can a TextAsset be built from a string (needed to swap map JSON in memory)?
//   W2 every frame: new ResourceManager.completeAssetDic keys under Map_10010 / map_far_world, with type,
//      frame and the map-path table (AssetBundlePathMatch) group entries the first time a group shows up;
//      also loadOperationDic keys for those groups (start of a load).
//   W3 when the field map exists: log frame, so the order "assets arrive -> map built" is visible.
//   W4 every 3 s: all ResourceManager.loadOperationDic keys still open (any group): a load that never
//      finishes shows up here.
//   TRACE: first calls of FieldMap's map-entry methods (MethodTrace).
//   W5 every 3 s: MapLoadProcessor task machine, running / queued task types (where map loading waits).
// Never save.
internal sealed class WorldMapProbe : MonoBehaviour
{
    internal static ConfigEntry<string> Mode;
    private static bool On => Mode != null && Mode.Value == "Log";
    private int _lastCount = -1, _lastOps = -1;
    private readonly HashSet<string> _seen = new(), _seenOps = new(), _groups = new();
    private bool _tested, _mapSeen;

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "WorldMap", "Off",
            new ConfigDescription("Log = log how FFV loads the world map assets (map_10010). Test only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (!On) return;
        try
        {
            var h = new HarmonyLib.Harmony(Plugin.Guid + ".wmaptrace");
            MethodTrace.Patch(h, typeof(global::FieldMap), "InitField", "InitSetup", "InitLoadParty", "InitFieldComplete",
                "InitChangeMap", "MapReady", "MapShowTitle", "ReadyToShowMap", "MapCompleted", "InitPlayer",
                "InitPlayerStatePlay", "InitPlayerStateResume", "StartFadeIn", "StartFadeOut", "AutoSave", "MapResumeCompleted");
        }
        catch (Exception e) { Plugin.L.LogError("[WMAP] trace failed: " + e); }
        try { IL2CPPChainloader.AddUnityComponent<WorldMapProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[WMAP] could not start: " + e); }
    }

    private static void L(string s) => Plugin.L.LogInfo($"[WMAP f{Time.frameCount}] " + s);

    private static bool Wanted(string k) =>
        k.IndexOf("Map_10010", StringComparison.OrdinalIgnoreCase) >= 0 ||
        k.IndexOf("map_far_world", StringComparison.OrdinalIgnoreCase) >= 0 ||
        k.IndexOf("_ff1", StringComparison.OrdinalIgnoreCase) >= 0;

    // Task type plus the method its handler delegate runs (and argument types for params tasks).
    internal static string Describe(Last.Management.ITask t)
    {
        if (t == null) return "null";
        var o = new Il2CppSystem.Object(t.Pointer);
        string name = o.GetIl2CppType().Name;
        try
        {
            var a = o.TryCast<Last.Management.ActionTaskProcess>();
            if (a?.handler != null) return $"{name}:{a.handler.Method?.DeclaringType?.Name}.{a.handler.Method?.Name}";
            var p = o.TryCast<Last.Management.ParamsActionTaskProcess>();
            if (p?.handler != null)
            {
                var args = new List<string>();
                if (p.args != null) foreach (var x in p.args) args.Add(x == null ? "null" : $"{x.GetIl2CppType().Name}={x.ToString()}");
                return $"{name}:{p.handler.Method?.DeclaringType?.Name}.{p.handler.Method?.Name}({string.Join(",", args)})";
            }
        }
        catch (Exception e) { return name + ":?" + e.Message; }
        return name;
    }

    private float _nextPending;
    private string _lastTasks = "";

    public void Update()
    {
        try
        {
            if (!_tested)
            {
                _tested = true;
                try
                {
                    var t = new TextAsset("{\"probe\":1}");
                    L($"W1 new TextAsset(string): text '{t.text}', bytes {t.bytes?.Length ?? -1}");
                }
                catch (Exception e) { L("W1 TextAsset(string) failed: " + e.Message); }
            }
            var rm = ResourceManager.Instance;
            var dic = rm?.completeAssetDic;
            if (dic != null && dic.Count != _lastCount)
            {
                _lastCount = dic.Count;
                foreach (var kv in dic)
                {
                    if (!Wanted(kv.Key) || !_seen.Add(kv.Key)) continue;
                    string type = kv.Value == null ? "null" : kv.Value.GetIl2CppType().Name;
                    string extra = "";
                    var ta = kv.Value?.TryCast<TextAsset>();
                    if (ta != null) extra = $" ({ta.text?.Length ?? -1} chars)";
                    var tx = kv.Value?.TryCast<Texture2D>();
                    if (tx != null) extra = $" ({tx.width}x{tx.height})";
                    L($"W2 + {kv.Key}  {type}{extra}");
                    Groups();
                }
            }
            var ops = rm?.loadOperationDic;
            if (ops != null && ops.Count != _lastOps)
            {
                _lastOps = ops.Count;
                foreach (var kv in ops)
                    if (Wanted(kv.Key) && _seenOps.Add(kv.Key)) L($"W2 load op {kv.Key}");
            }
            if (ops != null && Time.unscaledTime >= _nextPending)
            {
                _nextPending = Time.unscaledTime + 3f;
                var open = new List<string>();
                foreach (var kv in ops) open.Add(kv.Key);
                if (open.Count > 0) L($"W4 open loads ({open.Count}): {string.Join(" | ", open.Take(25))}");
            }
                var tm = Last.Map.MapLoadProcessor.Instance?.taskMachine;
                if (tm != null)
                {
                    string Names(Il2CppSystem.Collections.Generic.List<Last.Management.ITask> l)
                    {
                        if (l == null) return "null";
                        var n = new List<string>();
                        foreach (var t in l) n.Add(Describe(t));
                        return string.Join(", ", n);
                    }
                    string line = $"W5 f-change map tasks running [{Names(tm.runningTaskList)}] queued [{Names(tm.requestTaskQueue)}]";
                    if (line != _lastTasks) { _lastTasks = line; L(line); }
                }
            if (!_mapSeen && UnityEngine.Object.FindObjectOfType<FieldMap>() != null)
            {
                _mapSeen = true;
                L("W3 FieldMap exists");
            }
            Lists();
        }
        catch (Exception e) { L("error " + e.Message); }
    }

    // W6 (once per new key): FieldResourceLoader per-group lists (prefab / shader / material / sprite / atlas /
    // text / texture), keys and the first entries, for keys naming a world map or "world".
    private readonly HashSet<string> _lists = new();
    private void Lists()
    {
        var fr = Last.Map.FieldResourceLoader.instance;
        if (fr == null) return;
        void One(string label, Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Collections.Generic.List<string>> d)
        {
            if (d == null) return;
            foreach (var kv in d)
            {
                if (!_lists.Add(label + "/" + kv.Key)) continue;
                var items = new List<string>();
                if (kv.Value != null) foreach (var x in kv.Value) items.Add(x);
                L($"W6 {label}[{kv.Key}] ({items.Count}): {string.Join(" | ", items.Take(12))}");
            }
        }
        One("Prefab", fr.PrefabList); One("Shader", fr.ShaderList); One("Material", fr.MaterialList);
        One("Sprite", fr.SpriteList); One("Atlas", fr.SpriteAtlasList); One("Text", fr.TextAssetList);
        One("Texture", fr.TextureAssetList);
    }

    private void Groups()
    {
        var pm = Il2CppSystem.Asset.AssetBundlePathMatch.Instance?.originalData;
        if (pm == null) return;
        foreach (var g in new[] { "map_10010", "map_far_world" })
        {
            if (_groups.Contains(g) || !pm.ContainsKey(g)) continue;
            _groups.Add(g);
            var items = new List<string>();
            foreach (var kv in pm[g]) items.Add($"{kv.Key} -> {kv.Value}");
            L($"W2 path table '{g}' ({items.Count}): {string.Join(" | ", items.Take(40))}");
        }
    }
}
