using System.Collections.Generic;
using System.IO;
using Last.Management;

namespace FFV.FF1Mod;

/// <summary>
/// The speaker's name over FFI's story lines: FFI names each line's speaker by message key (ff1-cache/data/Message/
/// story_cha_en.txt: MSG_LAST_03 -> Garland). FFV keeps the same table (MessageManager.speakerDictionary, filled
/// lazily, and empty in FFI mode): Tick puts FFI's speakers in under our keys (MSG_FF1_*) whenever FFV rebuilds it.
/// The message window reads the dictionary itself (MessageManager.GetSpeaker is never called for a script's line).
/// </summary>
internal static class FfiSpeakers
{
    private static Dictionary<string, string>? _names;

    private static void Load()
    {
        _names = new();
        string file = Path.Combine(CacheSprites.CacheRoot, "data", "Message", "story_cha_en.txt");
        if (!File.Exists(file)) { Plugin.L.LogWarning($"[SPEAKERS] missing {file} (run the extractor)"); foreach (var (k, who, _) in FfiSummoner.Lines) _names[k] = who; return; }
        foreach (var line in File.ReadAllLines(file))
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0 || tab == line.Length - 1) continue;
            _names[FfiMaps.TextKey(line.Substring(0, tab))] = line.Substring(tab + 1);
        }
        foreach (var (k, who, _) in FfiSummoner.Lines) _names[k] = who;
        Plugin.L.LogInfo($"[SPEAKERS] {_names.Count} FFI lines with a speaker");
    }

    // every map tick (FfiMaps): put FFI's speakers into FFV's dictionary whenever FFV (re)builds it
    private static int _count = -1;
    internal static void Tick()
    {
        var mm = MessageManager.Instance;
        var sp = mm?.speakerDictionary;
        if (sp == null || sp.Count == _count) return;
        if (_names == null) Load();
        int ffv = sp.Count, added = 0;
        foreach (var (k, v) in _names!) if (!sp.ContainsKey(k)) { sp[k] = v; added++; }
        _count = sp.Count;
        if (added > 0)
        {
            string sample = "";
            int i = 0;
            foreach (var kv in sp) { if (i++ % 900 == 0) sample += $" {kv.Key}='{kv.Value}'"; }
            Plugin.L.LogInfo($"[SPEAKERS] {added} FFI speakers added to FFV's {ffv};{sample}");
        }
    }
}
