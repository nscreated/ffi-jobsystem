using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using Last.Interpreter;
using SC = Last.Interpreter.Instructions.SystemCall.Current;
using Last.Management;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's ending (docs/STORY-EVENTS.md section 6), three FFI system calls on FFV's staff roll:
///   エンディングメッセージ (Map_40003 sc_e_0044_2): the epilogue, MSG_EPL_01.. (our MSG_FF1_EPL_*), a paragraph
///                          at a time over the map's backdrop (FfiPrologue.Run).
///   スタッフロールテキスト生成 (Map_40004 sc_e_0044_3): FFV's CreateStaffRollTextCommon with FFI's 13 parts
///                          (01_FF1_sqex_dev .. 13_FF1_sqex_owner). EndRollManager.GetAsset serves them from
///                          ff1-cache/endroll/EndRoll (FFV's group has only its FF5 parts); the id -> text table
///                          (stuff_ja) is the same in both games, so FFV's own does.
///   スタッフロールメッセージ: FFV's StaffRollMessageCommon (the roll scrolls).
/// The rest of the ending's calls (スタッフロール読み込み / 読み込み待ち, エンディング：謝辞, キー入力待ち) are FFV's own.
/// </summary>
internal static class FfiEnding
{
    private static readonly string[] Parts =
    {
        "01_FF1_sqex_dev", "02_FF1_tose", "03_FF1_sqex_01", "04_FF1_sqex_02", "05_FF1_art", "06_FF1_tose_partner",
        "07_FF1_ptw_ja", "08_FF1_sound", "09_FF1_sqex_sea", "10_FF1_sqex_see", "11_FF1_ptw_uk", "12_FF1_lhw",
        "13_FF1_sqex_owner",
    };

    internal static int Epilogue(MainCore mc) => FfiPrologue.Run("EPILOGUE", () =>
        Enumerable.Range(1, 40).Select(i => MessageManager.Instance?.GetMessage(FfiMaps.TextKey($"MSG_EPL_{i:00}")) ?? "")
            .Where(t => t.Trim().Length > 0 && !t.StartsWith("MSG_")).ToArray());

    private static int _textCalls, _msgCalls, _lastText = -99, _lastMsg = -99;
    internal static int CreateText(MainCore mc)
    {
        var names = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStringArray(Parts);
        int r = SC.CreateStaffRollTextCommon(mc, names);
        if (r != _lastText || _textCalls++ == 0) Plugin.L.LogInfo($"[ENDING] staff roll text: {r} (call {_textCalls})");
        _lastText = r;
        return r;
    }

    internal static int Message(MainCore mc)
    {
        // FFV's three parts' times together (480 s): FFI's roll is as long as FFV's (1947 vs 1953 entries).
        // A test (AutoTest on) rolls in 30 s, to reach what follows.
        float time = SC.kStaffRollScrollTimeFirst + SC.kStaffRollScrollTimeSecond
                     + SC.kStaffRollScrollTimeThird;
        if (AutoTest.On) time = 30f;
        if (_msgCalls == 0)
            Plugin.L.LogInfo($"[ENDING] FFV's scroll times {SC.kStaffRollScrollTimeFirst} / "
                             + $"{SC.kStaffRollScrollTimeSecond} / {SC.kStaffRollScrollTimeThird}: FFI's roll {time} s");
        int r = SC.StaffRollMessageCommon(time, true);
        _msgCalls++;
        if (r != _lastMsg)
        {
            var c = Last.Endroll.EndRollClinet.Instance;
            Plugin.L.LogInfo($"[ENDING] staff roll message: {r} (call {_msgCalls}; playing {c?.IsPlaying()}, end waiting {c?.IsEndWaiting()})");
        }
        _lastMsg = r;
        return r;
    }

    internal static void Patch(Harmony h) =>
        h.Patch(AccessTools.Method(typeof(Last.Endroll.EndRollManager), nameof(Last.Endroll.EndRollManager.GetAsset)),
            prefix: new HarmonyMethod(typeof(FfiEnding), nameof(GetAssetPre)));

    private static bool GetAssetPre(string assetName, ref string __result)
    {
        string name = Path.GetFileNameWithoutExtension(assetName ?? "");
        if (!name.Contains("_FF1_")) { Plugin.L.LogInfo($"[ENDING] GetAsset '{assetName}' (FFV's)"); return true; }
        string file = Path.Combine(CacheSprites.CacheRoot, "endroll", "EndRoll", name + ".txt");
        if (!File.Exists(file)) { Plugin.L.LogWarning($"[ENDING] missing {file} (run the extractor)"); return true; }
        __result = File.ReadAllText(file);
        Plugin.L.LogInfo($"[ENDING] GetAsset '{assetName}' -> FFI's ({__result.Length} chars)");
        return false;
    }
}
