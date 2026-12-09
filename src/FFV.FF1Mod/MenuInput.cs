using System;
using System.Collections.Generic;
using UnityEngine;

namespace FFV.FF1Mod;

internal enum MenuKey { Up, Down, Left, Right, Confirm, Cancel, Done, Suggest }

// Menu input for our own screens (NewGameFlow, later the MO-5 party menu).
// Legacy UnityEngine.Input only: it reads the keyboard AND the DualSense while Time.timeScale = 0;
// the new InputSystem does not see the DualSense (MO-1 input recon, docs/RECENT-FINDINGS.md).
// Pad layout is chosen from the pad's name because the game's Xbox and DualShock axes overlap.
// Directions repeat while held (delay/interval on unscaled time). Poll() is safe to call more than once a
// frame; it only reads input once per frame.
internal static class MenuInput
{
    internal enum Layout { None, PlayStation, Xbox }

    internal static Layout Pad { get; private set; } = Layout.None;
    internal static string PadName { get; private set; } = "";
    internal static string LastSource { get; private set; } = "";

    private const float RepeatDelay = 0.40f;
    private const float RepeatInterval = 0.12f;
    private const float AxisOn = 0.5f;

    private static int _frame = -1;
    private static readonly List<MenuKey> _keys = new();
    private static float _nextPadCheck;
    private static int _dirH, _dirV;
    private static float _repeatH, _repeatV;

    // Joystick button numbers per layout (DualSense measured: 0 Square, 1 Cross, 2 Circle, 3 Triangle, 9 Options).
    // Xbox numbers are Unity's usual XInput layout (A 0, B 1, Y 3, Start 7): not measured yet.
    private static int BtnConfirm => Pad == Layout.Xbox ? 0 : 1;
    private static int BtnCancel => Pad == Layout.Xbox ? 1 : 2;
    private static int BtnSuggest => 3;
    private static int BtnDone => Pad == Layout.Xbox ? 7 : 9;

    internal static List<MenuKey> Poll()
    {
        if (Time.frameCount == _frame) return _keys;
        _frame = Time.frameCount;
        _keys.Clear();
        try
        {
            DetectPad();
            ReadKeyboard();
            if (Pad != Layout.None) ReadPadButtons();
            ReadDirections();
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning("[MENUIN] read failed: " + e.Message);
        }
        return _keys;
    }

    internal static string ButtonName(MenuKey k) => Pad switch
    {
        Layout.PlayStation => k switch
        {
            MenuKey.Confirm => "Cross", MenuKey.Cancel => "Circle", MenuKey.Suggest => "Triangle", MenuKey.Done => "Options",
            _ => k.ToString()
        },
        Layout.Xbox => k switch
        {
            MenuKey.Confirm => "A", MenuKey.Cancel => "B", MenuKey.Suggest => "Y", MenuKey.Done => "Start",
            _ => k.ToString()
        },
        _ => k.ToString()
    };

    private static void DetectPad()
    {
        if (Time.unscaledTime < _nextPadCheck) return;
        _nextPadCheck = Time.unscaledTime + 2f;
        string name = "";
        var names = Input.GetJoystickNames();
        if (names != null)
            foreach (var n in names)
                if (!string.IsNullOrWhiteSpace(n)) { name = n; break; }

        var layout = name.Length == 0 ? Layout.None
            : IsPlayStation(name) ? Layout.PlayStation
            : Layout.Xbox;
        if (layout != Pad || name != PadName)
        {
            Pad = layout;
            PadName = name;
            Plugin.L.LogInfo($"[MENUIN] pad: '{name}' -> {layout} layout");
        }
    }

    private static bool IsPlayStation(string n)
    {
        n = n.ToLowerInvariant();
        return n.Contains("wireless controller") || n.Contains("dualsense") || n.Contains("dualshock")
               || n.Contains("playstation") || n.Contains("ps4") || n.Contains("ps5");
    }

    private static void ReadKeyboard()
    {
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Add(MenuKey.Confirm, "key Enter");
        if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Escape)) Add(MenuKey.Cancel, "key Backspace/Esc");
        if (Input.GetKeyDown(KeyCode.Tab)) Add(MenuKey.Done, "key Tab");
        if (Input.GetKeyDown(KeyCode.Q)) Add(MenuKey.Suggest, "key Q");
    }

    private static void ReadPadButtons()
    {
        if (Btn(BtnConfirm)) Add(MenuKey.Confirm, "pad " + ButtonName(MenuKey.Confirm));
        if (Btn(BtnCancel)) Add(MenuKey.Cancel, "pad " + ButtonName(MenuKey.Cancel));
        if (Btn(BtnSuggest)) Add(MenuKey.Suggest, "pad " + ButtonName(MenuKey.Suggest));
        if (Btn(BtnDone)) Add(MenuKey.Done, "pad " + ButtonName(MenuKey.Done));
    }

    private static bool Btn(int n) => Input.GetKeyDown((KeyCode)((int)KeyCode.JoystickButton0 + n));

    private static void ReadDirections()
    {
        int h = 0, v = 0;
        string src = "";

        if (Input.GetKey(KeyCode.LeftArrow)) { h = -1; src = "key"; }
        else if (Input.GetKey(KeyCode.RightArrow)) { h = 1; src = "key"; }
        if (Input.GetKey(KeyCode.UpArrow)) { v = 1; src = "key"; }
        else if (Input.GetKey(KeyCode.DownArrow)) { v = -1; src = "key"; }

        if (Pad != Layout.None)
        {
            // D-pad first, then the left stick. L_Stick_V is inverted in the InputManager, so +1 = up.
            string dh = Pad == Layout.PlayStation ? "Dualshok_D_Pad_H" : "D_Pad_H";
            string dv = Pad == Layout.PlayStation ? "Dualshok_D_Pad_V" : "D_Pad_V";
            if (h == 0) { h = Dir(Axis(dh)); if (h != 0) src = "pad d-pad"; }
            if (v == 0) { v = Dir(Axis(dv)); if (v != 0) src = "pad d-pad"; }
            if (h == 0) { h = Dir(Axis("L_Stick_H")); if (h != 0) src = "pad stick"; }
            if (v == 0) { v = Dir(Axis("L_Stick_V")); if (v != 0) src = "pad stick"; }
        }

        Repeat(h, ref _dirH, ref _repeatH, MenuKey.Left, MenuKey.Right, src);
        Repeat(v, ref _dirV, ref _repeatV, MenuKey.Down, MenuKey.Up, src);
    }

    private static float Axis(string name)
    {
        try { return Input.GetAxisRaw(name); }
        catch { return 0f; }
    }

    private static int Dir(float v) => v > AxisOn ? 1 : v < -AxisOn ? -1 : 0;

    private static void Repeat(int dir, ref int held, ref float next, MenuKey neg, MenuKey pos, string src)
    {
        float now = Time.unscaledTime;
        if (dir == 0) { held = 0; return; }
        if (dir != held)
        {
            held = dir;
            next = now + RepeatDelay;
            Add(dir > 0 ? pos : neg, src);
        }
        else if (now >= next)
        {
            next = now + RepeatInterval;
            Add(dir > 0 ? pos : neg, src);
        }
    }

    private static void Add(MenuKey k, string src)
    {
        _keys.Add(k);
        LastSource = src;
    }
}
