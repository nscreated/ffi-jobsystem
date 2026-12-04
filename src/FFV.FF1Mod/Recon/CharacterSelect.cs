using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FFV.FF1Mod;

// Log-only probe for the FFI-style character select (Milestone 2).
// Mode: Off | Log.
// When BepInEx/ff1-cache/probe.now exists, loads FFI's new-game bundles from the
// user's own FFI install, logs what they contain, then unloads them.
// Nothing is instantiated and no stock UI or data is touched.
public class CharacterSelect : MonoBehaviour
{
    public CharacterSelect(IntPtr ptr) : base(ptr) { }

    internal static string Mode = "Off";
    internal static string Ff1Dir = "";

    private const string Tag = "[CHARSEL]";

    // Dependencies first, the new-game bundle last.
    private static readonly string[] Prefixes =
    {
        "key_icon_gamepadmode_assets_all_",
        "common_assets_all_",
        "key_menu_assets_all_",
        "key_newgame_assets_all_",
    };

    private static readonly Regex Interesting = new Regex(
        "new_?game|name_?content|character_?content|job_?content|command_?content|chara_?select|cursor",
        RegexOptions.IgnoreCase);

    private static bool _announced;
    private float _next;

    private void Update()
    {
        if (Mode != "Log") return;
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        try
        {
            var trigger = Path.Combine(BepInEx.Paths.BepInExRootPath, "ff1-cache", "probe.now");
            if (!_announced)
            {
                _announced = true;
                Plugin.L.LogInfo($"{Tag} armed. Create this file to run the probe: {trigger}");
            }
            if (!File.Exists(trigger)) return;
            try { File.Delete(trigger); } catch { }
            Probe();
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"{Tag} error: {e}");
            _next = Time.unscaledTime + 30f;
        }
    }

    private static string ResolveAaDir()
    {
        var game = Ff1Dir;
        if (string.IsNullOrWhiteSpace(game))
        {
            // dataPath = <common>/FINAL FANTASY V PR/FINAL FANTASY V_Data
            var data = Application.dataPath.Replace('\\', '/');
            var ffvDir = Path.GetDirectoryName(data);
            var common = Path.GetDirectoryName(ffvDir);
            game = Path.Combine(common, "FINAL FANTASY PR");
        }
        return Path.Combine(game, "FINAL FANTASY_Data", "StreamingAssets", "aa", "StandaloneWindows64");
    }

    private static void Probe()
    {
        var aa = ResolveAaDir();
        Plugin.L.LogInfo($"{Tag} probe start. dataPath={Application.dataPath}");
        Plugin.L.LogInfo($"{Tag} FFI aa dir: {aa} exists={Directory.Exists(aa)}");
        if (!Directory.Exists(aa))
        {
            Plugin.L.LogWarning($"{Tag} FFI folder not found. Set [NewGame] FF1GameDir in the cfg.");
            return;
        }

        LogLoadedBundles();
        var loaded = new List<AssetBundle>();
        foreach (var prefix in Prefixes)
        {
            string[] files;
            try { files = Directory.GetFiles(aa, prefix + "*.bundle"); }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"{Tag} {prefix}: directory scan failed: {e.Message}");
                continue;
            }
            if (files.Length == 0)
            {
                Plugin.L.LogWarning($"{Tag} {prefix}: no matching bundle");
                continue;
            }
            if (files.Length > 1)
                Plugin.L.LogWarning($"{Tag} {prefix}: {files.Length} matches, using the first");

            var path = files[0];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            AssetBundle ab = null;
            try { ab = AssetBundle.LoadFromFile(path); }
            catch (Exception e) { Plugin.L.LogError($"{Tag} {prefix}: LoadFromFile threw: {e.Message}"); }
            sw.Stop();

            if (ab == null)
            {
                Plugin.L.LogWarning($"{Tag} {prefix}: LoadFromFile returned null ({sw.ElapsedMilliseconds} ms) {Path.GetFileName(path)}");
                continue;
            }
            loaded.Add(ab);
            LogBundle(prefix, path, ab, sw.ElapsedMilliseconds);
        }

        for (int i = loaded.Count - 1; i >= 0; i--)
        {
            try { loaded[i].Unload(false); }
            catch (Exception e) { Plugin.L.LogWarning($"{Tag} unload failed: {e.Message}"); }
        }
        Plugin.L.LogInfo($"{Tag} probe done. loaded={loaded.Count} of {Prefixes.Length}, all unloaded");
    }

    // Lists AssetBundles already loaded in the process (read-only), so we can see whether
    // FFV's own copy of the same-named key_newgame bundle is in memory.
    private static void LogLoadedBundles()
    {
        try
        {
            var all = Resources.FindObjectsOfTypeAll<AssetBundle>();
            Plugin.L.LogInfo($"{Tag} AssetBundles already loaded: {all.Length}");
            int shown = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var b = all[i];
                if (b == null) continue;
                string n = b.name;
                bool target = n.StartsWith("de2cd863");
                if (target || shown < 25)
                {
                    Plugin.L.LogInfo($"{Tag}   loaded: {n}{(target ? "   <== same internal name as FFI key_newgame" : "")}");
                    if (!target) shown++;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"{Tag} loaded-bundle listing failed: {e.Message}");
        }
    }

    private static void LogBundle(string prefix, string path, AssetBundle ab, long ms)
    {
        try
        {
            var names = ab.GetAllAssetNames();
            int n = names == null ? 0 : names.Length;
            Plugin.L.LogInfo($"{Tag} OK {Path.GetFileName(path)} | {ms} ms | internal name='{ab.name}' | assets={n}");

            var shown = new List<string>();
            int matches = 0;
            for (int i = 0; i < n; i++)
            {
                var s = names[i];
                if (Interesting.IsMatch(s))
                {
                    matches++;
                    if (shown.Count < 40) shown.Add(s);
                }
            }
            if (shown.Count == 0)
                for (int i = 0; i < n && i < 5; i++) shown.Add(names[i]);

            Plugin.L.LogInfo($"{Tag}   interesting matches={matches}, showing {shown.Count}:");
            foreach (var s in shown) Plugin.L.LogInfo($"{Tag}     {s}");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"{Tag} {prefix}: listing failed: {e.Message}");
        }
    }
}
