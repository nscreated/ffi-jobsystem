using System;
using Il2CppSystem.Input;
using UnityEngine;

namespace FFV.FF1Mod;

// Presses game keys for the self-test through FFV's own input layer: InputListener has a built-in auto
// mode (IsAutoMode + autoInputKey) that the game's GetKey / GetKeyDown read. Hold(key, seconds) sets it,
// Tick() releases it when the time is up. Keys: Key.Action (confirm), Cancel, Menu, Up / Down / Left /
// Right, Start, ... (Il2CppSystem.Input.Key statics). Only AutoTest uses this; nothing else touches auto mode.
internal static class GameInput
{
    private static float _until = -1f;
    internal static string Holding { get; private set; } = "";

    internal static bool Ready => InputListener.Instance != null;

    internal static bool Hold(Key key, string label, float seconds)
    {
        var il = InputListener.Instance;
        if (il == null || key == null) return false;
        il.autoInputKey = key;
        il.IsAutoMode = true;
        _until = Time.unscaledTime + seconds;
        Holding = label;
        return true;
    }

    internal static void Release()
    {
        var il = InputListener.Instance;
        if (il != null) { il.IsAutoMode = false; il.autoInputKey = null; }
        _until = -1f;
        Holding = "";
    }

    internal static void Tick()
    {
        if (_until >= 0f && Time.unscaledTime >= _until) Release();
    }

    internal static Key ByName(string name) => name.ToLowerInvariant() switch
    {
        "action" or "confirm" or "a" => Key.Action,
        "cancel" or "b" => Key.Cancel,
        "menu" => Key.Menu,
        "up" => Key.Up,
        "down" => Key.Down,
        "left" => Key.Left,
        "right" => Key.Right,
        "start" => Key.Start,
        "select" => Key.Select,
        "shortcut" => Key.Shortcut,
        "switchleft" => Key.SwitchLeft,
        "switchright" => Key.SwitchRight,
        "pageup" => Key.PageUp,
        "pagedown" => Key.PageDown,
        _ => null,
    };
}
