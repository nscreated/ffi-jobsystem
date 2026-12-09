using System;
using System.Collections.Generic;
using Last.UI;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// Character sprites for the party screen, through FFV's own CharacterImageController
// (the same component the main menu uses): SetData(statusId, jobId) fills spriteList from the
// battle sprite assets (bc_ff5_pNNN_jNN). Returns null when nothing is loaded; the menu then shows text.
internal static class CharSprites
{
    private static GameObject _host;
    private static readonly Dictionary<long, Sprite> Cache = new();
    private static bool _logged;

    internal static Sprite Get(int status, int job)
    {
        long key = ((long)status << 32) | (uint)job;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        Sprite s = null;
        try { s = Load(status, job); }
        catch (Exception e) { Plugin.L.LogWarning($"[SPRITE] {status}/{job} failed: {e.GetType().Name}: {e.Message}"); }
        Cache[key] = s;
        return s;
    }

    private static Sprite Load(int status, int job)
    {
        if (_host == null)
        {
            _host = new GameObject("ff1mod_charimg_host");
            UnityEngine.Object.DontDestroyOnLoad(_host);
            _host.hideFlags = HideFlags.HideAndDontSave;
            LogLoadedSprites();
        }
        var go = new GameObject($"charimg_{status}_{job}");
        go.transform.SetParent(_host.transform, false);
        var img = go.AddComponent<Image>();
        var view = go.AddComponent<CharacterImageView>();
        view.mainImage = img;
        var ctrl = go.AddComponent<CharacterImageController>();
        ctrl.view = view;
        ctrl.SetData(status, job);

        var list = ctrl.spriteList;
        Sprite pick = null;
        var keys = new List<string>();
        if (list != null)
        {
            foreach (var kv in list)
            {
                int n = kv.Value?.Count ?? 0;
                keys.Add($"{kv.Key}x{n}");
                if (n > 0 && (pick == null || kv.Key == "Default_00")) pick = kv.Value[0];
            }
        }
        if (pick == null && img.sprite != null) pick = img.sprite;
        Plugin.L.LogInfo($"[SPRITE] status {status} job {job}: {(pick != null ? pick.name : "none")} " +
                         $"(lists {(list == null ? "null" : string.Join(" ", keys))})");
        UnityEngine.Object.Destroy(go);
        return pick;
    }

    private static void LogLoadedSprites()
    {
        if (_logged) return;
        _logged = true;
        int bc = 0, mo = 0;
        string first = null;
        foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
        {
            var n = sp.name;
            if (n.StartsWith("bc_ff5", StringComparison.Ordinal)) { bc++; first ??= n; }
            else if (n.StartsWith("mo_ff5", StringComparison.Ordinal)) mo++;
        }
        Plugin.L.LogInfo($"[SPRITE] in memory at menu open: bc_ff5 {bc} (first {first ?? "-"}), mo_ff5 {mo}");
    }
}
