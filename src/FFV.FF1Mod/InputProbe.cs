using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FFV.FF1Mod;

// Recon, log-only. Checks which input API can read the keyboard and the gamepad (legacy
// UnityEngine.Input and the new Unity.InputSystem) and logs every frame in which a watched
// key/button was pressed, with Time.timeScale. Changes nothing.
public class InputProbe : MonoBehaviour
{
    public InputProbe(IntPtr ptr) : base(ptr) { }

    internal static ConfigEntry<string> Mode;

    private const int MaxLines = 300;
    private int _lines;
    private bool _announced, _legacyDead, _newDead, _errLogged;
    private float _nextDeviceLog;

    private static readonly KeyCode[] Keys =
    {
        KeyCode.Return, KeyCode.Backspace, KeyCode.Tab, KeyCode.Q, KeyCode.Escape,
        KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow
    };

    internal static void Start(ConfigFile cfg)
    {
        Mode = cfg.Bind("Recon", "InputProbe", "Off",
            new ConfigDescription(
                "Log = log which input APIs can read the keyboard and gamepad, and every frame with a watched key/button press (with timeScale). Read-only.",
                new AcceptableValueList<string>("Off", "Log")));
        if (Mode.Value == "Off") return;
        try { IL2CPPChainloader.AddUnityComponent<InputProbe>(); }
        catch (Exception e) { Plugin.L.LogError("[INP] could not start probe: " + e); }
    }

    public void Update()
    {
        if (_lines >= MaxLines) return;
        try
        {
            if (!_announced)
            {
                _announced = true;
                string legacy;
                try { var any = Input.anyKey; legacy = "works"; }
                catch (Exception e) { legacy = "FAILED: " + e.GetType().Name; _legacyDead = true; }
                string nw;
                try { nw = Keyboard.current != null ? "keyboard present" : "keyboard null"; if (Keyboard.current == null) _newDead = true; }
                catch (Exception e) { nw = "FAILED: " + e.GetType().Name; _newDead = true; }
                Plugin.L.LogInfo($"[INP {Time.realtimeSinceStartup:F2}] legacy Input: {legacy}; new InputSystem: {nw}");
            }

            // Log connected pads (legacy names and new-system current pad) when they change, checked every 2 s.
            if (Time.unscaledTime >= _nextDeviceLog)
            {
                _nextDeviceLog = Time.unscaledTime + 2f;
                string legacyPads = "?";
                try
                {
                    var names = Input.GetJoystickNames();
                    legacyPads = names == null ? "null" : names.Length + " [" + string.Join("|", names) + "]";
                }
                catch (Exception e) { legacyPads = "FAILED: " + e.GetType().Name; }
                string newPad = "none";
                try { var gp = Gamepad.current; if (gp != null) newPad = gp.displayName + " (" + gp.layout + ")"; }
                catch (Exception e) { newPad = "FAILED: " + e.GetType().Name; }
                string sig = legacyPads + " / " + newPad;
                if (sig != _lastDevices)
                {
                    _lastDevices = sig;
                    Plugin.L.LogInfo($"[INP {Time.realtimeSinceStartup:F2}] pads: legacy={legacyPads}; new={newPad}");
                }
            }

            var hits = new List<string>();

            if (!_legacyDead)
            {
                try
                {
                    foreach (var k in Keys) if (Input.GetKeyDown(k)) hits.Add("legacy:" + k);
                    for (int i = 0; i < 20; i++)
                        if (Input.GetKeyDown((KeyCode)(330 + i))) hits.Add("legacy:JoyBtn" + i);
                }
                catch (Exception e) { _legacyDead = true; Plugin.L.LogWarning("[INP] legacy read failed: " + e.GetType().Name); }

                // Named axes from the game's InputManager (stick and d-pad, Xbox and DualShock layouts).
                // Log a transition each time an axis crosses +/-0.5.
                for (int a = 0; a < Axes.Length; a++)
                {
                    if (_axisDead[a]) continue;
                    try
                    {
                        float v = Input.GetAxisRaw(Axes[a]);
                        int dir = v > 0.5f ? 1 : v < -0.5f ? -1 : 0;
                        if (dir != _axisDir[a])
                        {
                            _axisDir[a] = dir;
                            if (dir != 0) hits.Add($"axis:{Axes[a]}{(dir > 0 ? "+" : "-")}({v:F2})");
                        }
                    }
                    catch (Exception e) { _axisDead[a] = true; Plugin.L.LogWarning($"[INP] axis {Axes[a]} failed: {e.GetType().Name}"); }
                }
            }

            if (!_newDead)
            {
                try
                {
                    var kb = Keyboard.current;
                    if (kb == null) { _newDead = true; }
                    else
                    {
                        if (kb.enterKey.wasPressedThisFrame) hits.Add("new:Return");
                        if (kb.backspaceKey.wasPressedThisFrame) hits.Add("new:Backspace");
                        if (kb.tabKey.wasPressedThisFrame) hits.Add("new:Tab");
                        if (kb.qKey.wasPressedThisFrame) hits.Add("new:Q");
                        if (kb.escapeKey.wasPressedThisFrame) hits.Add("new:Escape");
                        if (kb.upArrowKey.wasPressedThisFrame) hits.Add("new:Up");
                        if (kb.downArrowKey.wasPressedThisFrame) hits.Add("new:Down");
                        if (kb.leftArrowKey.wasPressedThisFrame) hits.Add("new:Left");
                        if (kb.rightArrowKey.wasPressedThisFrame) hits.Add("new:Right");
                    }
                }
                catch (Exception e) { _newDead = true; Plugin.L.LogWarning("[INP] new-system keyboard read failed: " + e.GetType().Name); }

                try
                {
                    var gp = Gamepad.current;
                    if (gp != null)
                    {
                        if (gp.dpad.up.wasPressedThisFrame) hits.Add("pad:DUp");
                        if (gp.dpad.down.wasPressedThisFrame) hits.Add("pad:DDown");
                        if (gp.dpad.left.wasPressedThisFrame) hits.Add("pad:DLeft");
                        if (gp.dpad.right.wasPressedThisFrame) hits.Add("pad:DRight");
                        if (gp.leftStick.up.wasPressedThisFrame) hits.Add("pad:StickUp");
                        if (gp.leftStick.down.wasPressedThisFrame) hits.Add("pad:StickDown");
                        if (gp.leftStick.left.wasPressedThisFrame) hits.Add("pad:StickLeft");
                        if (gp.leftStick.right.wasPressedThisFrame) hits.Add("pad:StickRight");
                        if (gp.buttonSouth.wasPressedThisFrame) hits.Add("pad:South");
                        if (gp.buttonEast.wasPressedThisFrame) hits.Add("pad:East");
                        if (gp.buttonWest.wasPressedThisFrame) hits.Add("pad:West");
                        if (gp.buttonNorth.wasPressedThisFrame) hits.Add("pad:North");
                        if (gp.startButton.wasPressedThisFrame) hits.Add("pad:Start");
                        if (gp.selectButton.wasPressedThisFrame) hits.Add("pad:Select");
                        if (gp.leftShoulder.wasPressedThisFrame) hits.Add("pad:LB");
                        if (gp.rightShoulder.wasPressedThisFrame) hits.Add("pad:RB");
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning("[INP] new-system gamepad read failed: " + e.GetType().Name); }
            }

            if (hits.Count > 0)
            {
                _lines++;
                Plugin.L.LogInfo($"[INP {Time.realtimeSinceStartup:F2}] f{Time.frameCount} ts={Time.timeScale} {string.Join(" ", hits)}");
            }
        }
        catch (Exception e)
        {
            if (!_errLogged) { _errLogged = true; Plugin.L.LogError("[INP] update failed: " + e); }
        }
    }

    private string _lastDevices = "";

    private static readonly string[] Axes =
    {
        "L_Stick_H", "L_Stick_V", "D_Pad_H", "D_Pad_V", "Dualshok_D_Pad_H", "Dualshok_D_Pad_V",
        "R_Stick_H", "R_Stick_V", "Dualshok_R_H_Stick", "Dualshok_R_V_Stick", "L_Trigger", "R_Trigger"
    };
    private readonly int[] _axisDir = new int[Axes.Length];
    private readonly bool[] _axisDead = new bool[Axes.Length];
}
