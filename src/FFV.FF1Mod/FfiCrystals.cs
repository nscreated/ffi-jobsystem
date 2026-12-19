using System;
using Last.Interpreter;
using Last.Management;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's crystal lighting calls (黄色 / 赤色 / 青色 / 緑色クリスタル点灯: Earth after Lich, Fire after Marilith, Water
/// after Kraken, Wind after Tiamat) and the class change (クラスチェンジ, Bahamut). Each sets its milestone
/// (JobSystem: the jobs it releases, the Bahamut promotion) and gives its summon to the party (STORY-EVENTS decision
/// 6: Earth Odin, Fire Carbuncle, Water Leviathan, Wind Phoenix, class change Bahamut), then shows FFV's own
/// "Learned (MAGC_N)!" (MSG_SYSTEM_057) in an FFV window while the script waits (Core.Blank), so the scene's
/// instructions stay as FFI wrote them.
/// </summary>
internal static class FfiCrystals
{
    // FFV's summon contents (content type 4): Carbuncle 437, Syldra 438, Odin 439, Phoenix 440, Leviathan 441, Bahamut 442
    internal const int Carbuncle = 437, Syldra = 438, Odin = 439, Phoenix = 440, Leviathan = 441, Bahamut = 442;
    private const float FadeIn = 0.3f, Hold = 2.5f, FadeOut = 0.3f;

    private static float _start = -1f;
    private static GameObject? _go;
    private static CanvasGroup? _group;

    internal static int Earth(MainCore mc) => Light(JobSystem.Milestone.Earth, Odin, "Earth");
    internal static int Fire(MainCore mc) => Light(JobSystem.Milestone.Fire, Carbuncle, "Fire");
    internal static int Water(MainCore mc) => Light(JobSystem.Milestone.Water, Leviathan, "Water");
    internal static int Wind(MainCore mc) => Light(JobSystem.Milestone.Wind, Phoenix, "Wind");
    internal static int ClassChange(MainCore mc) => Light(JobSystem.Milestone.Bahamut, Bahamut, "class change");

    private static int Light(JobSystem.Milestone m, int summon, string what)
    {
        if (_start < 0f)
        {
            JobSystem.SetMilestone(m, true);
            string name = Give(summon);
            Plugin.L.LogInfo($"[CRYSTALS] {what}: milestone {m}, summon {summon} ({name})");
            string text = (MessageManager.Instance?.GetMessage("MSG_SYSTEM_057") ?? "Learned (MAGC_N)!").Replace("(MAGC_N)", name);
            Show(text);
            _start = Time.unscaledTime;
        }
        float t = Time.unscaledTime - _start;
        float a = t < FadeIn ? t / FadeIn : t < FadeIn + Hold ? 1f : Mathf.Clamp01(1f - (t - FadeIn - Hold) / FadeOut);
        if (_group != null) _group.alpha = a;
        if (t < FadeIn + Hold + FadeOut) return Core.Blank;
        Hide();
        _start = -1f;
        return Core.Next;
    }

    /// <summary>The summon into the party's magic (as FFV's own summon battles give it); its name, icon tag dropped.</summary>
    internal static string Give(int content)
    {
        try
        {
            new UserDataClient().AddOwnedMagic(content);
            new OwnedCharacterClient().UpdateOwnedMagicFromHisotry();
        }
        catch (Exception e) { Plugin.L.LogWarning($"[CRYSTALS] summon {content} not given: {e.Message}"); }
        var row = Last.Data.Master.MasterManager.Instance?.GetData<Last.Data.Master.Content>(content);
        string name = row == null ? "" : MessageManager.Instance?.GetMessage(row.MesIdName) ?? "";
        return System.Text.RegularExpressions.Regex.Replace(name, "<[^>]+>", "");
    }

    private static void Show(string text)
    {
        Hide();
        var root = MenuUi.Canvas("ffi_crystal", out var go);
        _go = go;
        UnityEngine.Object.DontDestroyOnLoad(_go);
        _go.GetComponent<Canvas>().sortingOrder = 29000;
        var bg = _go.transform.Find("black");
        if (bg != null) UnityEngine.Object.Destroy(bg.gameObject);   // the scene shows through
        _group = _go.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        var win = MenuUi.Window(root, "notice", 560, 60, 800, 110);
        MenuUi.Label(win, text, 0, 0, 800, 110, 44, MenuUi.White, TextAnchor.MiddleCenter);
    }

    private static void Hide()
    {
        if (_go != null) UnityEngine.Object.Destroy(_go);
        _go = null;
        _group = null;
    }
}
