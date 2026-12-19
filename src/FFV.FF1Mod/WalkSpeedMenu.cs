using System;
using System.Linq;
using HarmonyLib;
using Last.UI;
using Last.UI.KeyInput;
using UnityEngine;

namespace FFV.FF1Mod;

// A "Walking Speed" row (Original / Classic / Fast) in the title's Options and the main menu's Config, next to
// Auto-Dash. It sets [Field] WalkSpeed, at once and for the next launches (WalkSpeed.Set). As GameSwitchMenu's row:
// a copy of a Left/Right row with its own data and a command type FFV doesn't use. The title's window is the base
// class, the main menu's FFV's own subclass; both call UpdateController while open, and only then, so nothing is
// searched for during play.
internal static class WalkSpeedMenu
{
    private const ConfigCommandType RowType = (ConfigCommandType)1002;

    internal static void Patch(Harmony h)
    {
        HarmonyMethod Mine(string n) => new(typeof(WalkSpeedMenu), n);
        foreach (var t in new[] { typeof(ConfigActualDetailsControllerBase), typeof(Serial.FF5.UI.KeyInput.ConfigActualDetailsController) })
        {
            // FFV's per-row setup doesn't know our type
            foreach (var name in new[] { "SetCommandNameList", "SetCommandUseType", "SetDropDownItemList" })
                if (AccessTools.DeclaredMethod(t, name) is { } m) h.Patch(m, prefix: Mine(nameof(SkipOurs)));
            h.Patch(AccessTools.DeclaredMethod(t, "SwitchDescriptionText"), postfix: Mine(nameof(Description)));
            h.Patch(AccessTools.DeclaredMethod(t, "UpdateController"), postfix: Mine(nameof(Update)));
        }
    }

    private static ConfigCommandType TypeOf(ConfigCommandController c)
    {
        try { return c?.ConfigCommandsData?.ConfigCommandType ?? ConfigCommandType.None; } catch { return ConfigCommandType.None; }
    }

    private static bool SkipOurs(ConfigCommandController __0) => TypeOf(__0) != RowType;

    private static void Description(ConfigCommandType __0, ref string __result)
    {
        if (__0 == RowType) __result = "Set the walking speed on maps. Classic is the SNES's pace; Fast is about 1.5 times the original.";
    }

    private static ConfigActualDetailsControllerBase? _window;
    private static ConfigCommandController? _row;
    private static bool _failed;

    private static void Update(ConfigActualDetailsControllerBase __instance)
    {
        if (_failed) return;
        try
        {
            if (_window == null || _row == null || _window.Pointer != __instance.Pointer)
            {
                _row = Find(__instance) ?? Add(__instance);
                if (_row == null) return;
                _window = __instance;
                Show(_row);
            }
            // Left / Right moves the row's choice the game's own way; it is read and applied here
            int i = Math.Clamp(_row.TargetIndex, 0, WalkSpeed.Modes.Length - 1);
            if (WalkSpeed.Modes[i] == WalkSpeed.Mode) return;
            WalkSpeed.Set(WalkSpeed.Modes[i]);
            Show(_row);
        }
        catch (Exception e) { _failed = true; Plugin.L.LogWarning("[WALKMENU] " + e); }
    }

    private static void Show(ConfigCommandController row)
    {
        row.SetTargetIndex(Array.IndexOf(WalkSpeed.Modes, WalkSpeed.Mode));
        row.SetArrowChangeText(WalkSpeed.Mode);
        row.SetNameText("Walking Speed");
        try { row.UpdateArrow(); } catch { }
    }

    private static ConfigCommandController? Find(ConfigActualDetailsControllerBase window)
    {
        foreach (var r in window.CommandList) if (TypeOf(r) == RowType) return r;
        return null;
    }

    private static ConfigCommandController? Add(ConfigActualDetailsControllerBase window)
    {
        var list = window.CommandList;
        if (list == null || list.Count == 0) return null;
        int at = -1;
        foreach (var want in new[] { ConfigCommandType.IsAutoDash, ConfigCommandType.BgmType, ConfigCommandType.MessageSpeed, ConfigCommandType.BattleMode })
        {
            for (int i = 0; i < list.Count && at < 0; i++)
                if (TypeOf(list[i]) == want && list[i].gameObject.activeSelf) at = i;
            if (at >= 0) break;
        }
        string rows = "";
        foreach (var r in list) rows += $" {TypeOf(r)}{(r != null && r.gameObject.activeSelf ? "" : "(off)")}";
        if (at < 0) { _failed = true; Plugin.L.LogWarning($"[WALKMENU] no row to copy in {window.name}:{rows}"); return null; }
        var src = list[at];
        var go = UnityEngine.Object.Instantiate(src.gameObject, src.transform.parent);
        go.name = "ffv_walking_speed";
        go.transform.SetSiblingIndex(src.transform.GetSiblingIndex() + 1);
        var row = go.GetComponent<ConfigCommandController>();
        row.commandsData = new ConfigCommandsData { configCommandType = RowType, commandUseType = src.ConfigCommandsData.CommandUseType };
        var names = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var n in WalkSpeed.Modes) names.Add(n);
        row.nameList = names;
        row.SetFocus(false, true);
        list.Insert(at + 1, row);
        Plugin.L.LogInfo($"[WALKMENU] 'Walking Speed' added after {TypeOf(src)}, showing {WalkSpeed.Mode}; rows were:{rows}");
        return row;
    }
}
