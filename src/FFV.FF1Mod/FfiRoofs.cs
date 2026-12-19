using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using UnityEngine;
using Last.Management;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's roofs (MapEntryRoofControl). Many of FFI's maps (Castle Cornelia, the Western Keep, the Chaos Shrine, the
/// Earth Cave...) carry a roof copy of their tiles: UpperLayer / CeilLayer, the same tiles from the tileset's
/// second half, where a room's inside is drawn black (hidden in the Tiled data on 24 maps, visible on others). FFI shows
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

    // a roof copy's tiles: a visible layer's tile + half the tileset + one of these (the tileset's second half,
    // a little shifted): 496..528 with FFI's 1024-tile sets, 1008..1040 with the 2048-tile ones (map_chip_04_00:
    // the Sunken Shrine, whose roofs a fixed 512 missed: its rooms stayed black with the party inside)
    private static readonly int[] RoofShifts = { -16, -4, -2, -1, 0, 16 };
    private const double RoofShare = 0.6;
    // the 2048-tile sets (the Sunken Shrine): Upper copies only the rooms, 0.56..0.59 of its tiles; the town
    // interiors that must keep their Ceil (0.571) are 1024-tile sets, the nearest 2048 layer that is no roof 0.468
    private const double BigSetShare = 0.5;

    /// <summary>Serving a tilemap (FfiMaps): its roof layers, Upper / Ceil when hidden in the Tiled data or when at
    /// least RoofShare of their tiles are a Bottom / Ground tile + a RoofShifts shift from half the tileset (the Earth Cave's
    /// B5 keeps them visible). A real upper level (the Mirage Tower: about 0) is not a roof.</summary>
    internal static void Note(string mapName, string tilemap)
    {
        var tiles = new Dictionary<string, (JsonArray data, bool hidden)>();
        void Scan(JsonArray? layers)
        {
            if (layers == null) return;
            foreach (var l in layers)
            {
                if (l == null) continue;
                if ((string?)l["type"] == "tilelayer" && l["data"] is JsonArray d)
                    tiles[(string?)l["name"] ?? ""] = (d, l["visible"] is JsonValue v && v.TryGetValue<bool>(out bool vis) && !vis);
                Scan(l["layers"] as JsonArray);
            }
        }
        int half = 512;
        try
        {
            var root = JsonNode.Parse(tilemap);
            Scan(root?["layers"] as JsonArray);
            if (root?["tilesets"] is JsonArray ts && ts.Count > 0 && (int?)ts[0]?["tilecount"] is int tc && tc >= 2) half = tc / 2;
        }
        catch { return; }
        var offsets = new HashSet<int>();
        foreach (var d in RoofShifts) offsets.Add(half + d);
        var roof = new List<string>();
        var why = new List<string>();
        foreach (var name in RoofLayers)
        {
            if (!tiles.TryGetValue(name, out var t)) continue;
            double share = 0;
            foreach (var src in new[] { "BottomLayer", "GroundLayer" })
                if (tiles.TryGetValue(src, out var b)) share = Math.Max(share, Share(t.data, b.data, offsets));
            if (t.hidden || share >= (half >= 1024 ? BigSetShare : RoofShare)) { roof.Add(name); why.Add($"{name} {(t.hidden ? "hidden" : "")} {share:0.00}"); }
        }
        // Ceil alone, shown in the Tiled data, is no roof: it blacks nothing out on any map where that is so (measured
        // 2026-12-19). It is the town interiors' front layer: the churches' candle flames, the tops of walls and shelves
        if (roof.Count == 1 && roof[0] == "CeilLayer" && !tiles["CeilLayer"].hidden) roof.Clear();
        if (roof.Count > 0) { Roofs[mapName] = roof; _why[mapName] = string.Join(", ", why); }
    }

    private static readonly Dictionary<string, string> _why = new();

    private static double Share(JsonArray roof, JsonArray under, HashSet<int> offsets)
    {
        int n = 0, copy = 0;
        for (int i = 0; i < roof.Count && i < under.Count; i++)
        {
            int a = (int?)roof[i] ?? 0, b = (int?)under[i] ?? 0;
            if (a <= 1) continue;
            n++;
            if (offsets.Contains(a - b)) copy++;
        }
        return n == 0 ? 0 : (double)copy / n;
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
            Plugin.L.LogInfo($"[ROOFS] map {map} ({Name(map)}): roof layers {_why.GetValueOrDefault(Name(map))} ({_roof.Count} renderers)");
        }
        if (_player == null) _player = Field.Player;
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
