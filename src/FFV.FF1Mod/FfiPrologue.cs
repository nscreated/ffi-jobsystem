using System;
using Last.Interpreter;
using Last.Management;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

/// <summary>
/// FFI's prologue after the bridge (Map_40001 sc_e_0006_1, system call プロローグメッセージ): MSG_PRL_01 (our
/// MSG_FF1_PRL_01, FfiMaps' story text) over the map's starry backdrop (map_far_map_40001, FfiMaps.FarGroups).
/// Its six paragraphs are shown one at a time the way the opening shows its lines (Opening: fade in, hold, fade
/// out); the script waits on the call (Core.Blank) until the last one is gone. Skip (FfiSceneSkip) fades out the
/// paragraph on screen and drops the rest; the epilogue, which shares Run, has no Skip.
/// </summary>
internal static class FfiPrologue
{
    internal const string CallName = "プロローグメッセージ";
    private const float FadeIn = 1.5f, Hold = 5f, FadeOut = 1.5f, SkipFade = 0.3f;
    private static string[] _parts;
    private static int _part = -1;
    private static float _start, _alpha;
    private static GameObject _go;
    private static Text _text;

    internal static int Call(MainCore mc) => Run("PROLOGUE", () =>
        (MessageManager.Instance?.GetMessage("MSG_FF1_PRL_01") ?? "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries));

    // shared with the epilogue (FfiEnding): paragraphs one at a time, the script waiting until the last is gone
    private static string _tag;
    internal static int Run(string tag, Func<string[]> parts)
    {
        if (_part < 0)
        {
            _tag = tag;
            _parts = parts();
            if (_parts.Length == 0) { Plugin.L.LogWarning($"[{tag}] no text: skipped"); return Core.Next; }
            Show();
            _part = 0;
            _start = Time.unscaledTime;
            _text.text = _parts[0];
            Plugin.L.LogInfo($"[{tag}] {_parts.Length} paragraphs");
        }
        if (_tag == "PROLOGUE" && FfiSceneSkip.Fast)
        {
            _alpha -= Time.unscaledDeltaTime / SkipFade;
            if (_alpha > 0f) { Alpha(_alpha); return Core.Blank; }
            Plugin.L.LogInfo($"[{_tag}] skipped at paragraph {_part + 1}/{_parts.Length}");
            Hide();
            _part = -1;
            return Core.Next;
        }
        float t = Time.unscaledTime - _start;
        float a = t < FadeIn ? t / FadeIn : t < FadeIn + Hold ? 1f : Mathf.Clamp01(1f - (t - FadeIn - Hold) / FadeOut);
        Alpha(a);
        if (t < FadeIn + Hold + FadeOut) return Core.Blank;
        _part++;
        if (_part < _parts.Length)
        {
            _start = Time.unscaledTime;
            _text.text = _parts[_part];
            Plugin.L.LogInfo($"[{_tag}] paragraph {_part + 1}/{_parts.Length}");
            Alpha(0f);
            return Core.Blank;
        }
        Hide();
        _part = -1;
        Plugin.L.LogInfo($"[{_tag}] done");
        return Core.Next;
    }

    private static void Show()
    {
        if (_go != null) return;
        var root = MenuUi.Canvas("ffi_prologue", out _go);
        UnityEngine.Object.DontDestroyOnLoad(_go);
        _go.GetComponent<Canvas>().sortingOrder = 29000;
        var bg = _go.transform.Find("black");
        if (bg != null) UnityEngine.Object.Destroy(bg.gameObject);   // the map's backdrop shows through
        _text = MenuUi.Label(root, "", 210, 390, 1500, 300, 51, MenuUi.White, TextAnchor.MiddleCenter);
        _text.horizontalOverflow = HorizontalWrapMode.Wrap;    // a long paragraph (MSG_EPL_08) breaks into lines
                                                                // inside the box instead of running off the screen
        Alpha(0f);
    }

    private static void Alpha(float a)
    {
        _alpha = a;
        if (_text == null) return;
        _text.color = new Color(1f, 1f, 1f, a);
        var sh = _text.GetComponent<Shadow>();
        if (sh != null) sh.effectColor = new Color(0f, 0f, 0f, 0.8f * a);
    }

    private static void Hide()
    {
        if (_go != null) UnityEngine.Object.Destroy(_go);
        _go = null;
        _text = null;
    }
}
