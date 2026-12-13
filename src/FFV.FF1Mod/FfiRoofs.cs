using System.Collections.Generic;
using System.Text.Json.Nodes;
using UnityEngine;
using Last.Management;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's roofs (MapEntryRoofControl). 24 of FFI's maps (Castle Cornelia, the Western Keep, the Chaos Shrine, the
/// Earth Cave...) carry a roof copy of their tiles: UpperLayer / CeilLayer, hidden in the Tiled data
/// (visible false), the same tiles from the tileset's second half, where a room's inside is drawn black. FFI shows
/// them while the party walks outside the rooms (on the upper level: object layer 2, ToUpper) and hides them inside
/// (ToBottom, layer 0). FFV draws every tile layer of a map as its own renderer at a fixed depth (Bottom z 350,
/// Ground 250, Upper 150, Ceil 50) and the party's level as its z (349 on Bottom, 149 on Upper): so the roof
/// renderers are on while the party's z is above the Ground layer's (outside), off below it (inside).
/// (Pravoka's hidden BottomWater is water, not a roof: not touched.)
/// </summary>
internal static class FfiRoofs
{
    private static readonly HashSet<string> RoofLayers = new() { "UpperLayer", "CeilLayer" };
    // map name (Map_20081_1) -> its hidden roof layers
    private static readonly Dictionary<string, List<string>> Roofs = new();
    private static Dictionary<int, string>? _names;

    /// <summary>Serving a tilemap (FfiMaps): its hidden roof layers.</summary>
    internal static void Note(string mapName, string tilemap)
    {
        var hidden = new List<string>();
        void Scan(JsonArray? layers)
        {
            if (layers == null) return;
            foreach (var l in layers)
            {
                if (l == null) continue;
                if ((string?)l["type"] == "tilelayer" && RoofLayers.Contains((string?)l["name"] ?? "")
                    && l["visible"] is JsonValue v && v.TryGetValue<bool>(out bool vis) && !vis)
                    hidden.Add((string)l["name"]!);
                Scan(l["layers"] as JsonArray);
            }
        }
        try { Scan(JsonNode.Parse(tilemap)?["layers"] as JsonArray); } catch { return; }
        if (hidden.Count > 0) Roofs[mapName] = hidden;
    }

    private static int _map = -1;
    private static readonly List<Renderer> _roof = new();
    private static bool? _shown;
    private static Last.Entity.Field.FieldPlayer? _player;
    private static float _find;

    /// <summary>Every frame on the field (FfiMaps.Tick): the roofs of the map the party is on.</summary>
    internal static void Tick()
    {
        int map;
        try { map = UserDataManager.Instance().CurrentMapId; } catch { return; }
        if (map != _map) { _map = map; _roof.Clear(); _shown = null; _find = 0; _player = null; }
        if (map <= 1000 || !Roofs.TryGetValue(Name(map), out var layers)) return;
        // the layer renderers (LayerName_opaque / _transparent under MainView), found once the map is built
        if (_roof.Count == 0 || _roof[0] == null)
        {
            if (Time.unscaledTime < _find) return;
            _find = Time.unscaledTime + 0.5f;
            _roof.Clear();
            var mv = GameObject.Find("MainViewMapRenderer/MainView");
            if (mv == null) return;
            for (int i = 0; i < mv.transform.childCount; i++)
            {
                var c = mv.transform.GetChild(i);
                int cut = c.name.LastIndexOf('_');
                if (cut > 0 && layers.Contains(c.name.Substring(0, cut)) && c.GetComponent<Renderer>() is Renderer r) _roof.Add(r);
            }
            if (_roof.Count == 0) return;
            _shown = null;
            Plugin.L.LogInfo($"[ROOFS] map {map} ({Name(map)}): roof layers {string.Join(", ", layers)} ({_roof.Count} renderers)");
        }
        if (_player == null) _player = Object.FindObjectOfType<Last.Entity.Field.FieldPlayer>();
        var pl = _player;
        if (pl == null) return;
        bool outside = pl.transform.position.z < 200f;
        if (_shown == outside) return;
        _shown = outside;
        foreach (var r in _roof) if (r != null) r.enabled = outside;
        Plugin.L.LogInfo($"[ROOFS] map {map}: party {(outside ? "outside: roofs on" : "inside: roofs off")} (z {pl.transform.position.z:0})");
    }

    private static string Name(int map)
    {
        if (_names == null)
        {
            _names = new();
            foreach (var row in FfiMapRows.Map)
            {
                var p = row.Split(',');
                if (int.TryParse(p[0], out int id)) _names[id] = p[1];
            }
        }
        return _names.TryGetValue(map, out var n) ? n : "";
    }
}
