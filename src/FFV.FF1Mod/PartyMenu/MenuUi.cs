using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// Small uGUI toolkit for our own screens, built in code. Layout units: a 1920x1080 area, top-left origin,
// centred on screen (CanvasScaler Expand keeps the whole area visible on 16:10 too).
// Look: FFV's own UI_Common_* sprites (the same ones FFI uses), found among loaded sprites at runtime:
//   WindowFrame04 = blue gradient fill, WindowFrame01 = silver 9-slice frame, Cursor01 = hand,
//   WhiteLine01 = divider, Frame01 = thin box outline. Plain colours are used if a sprite is missing.
internal static class MenuUi
{
    internal static readonly Color White = new(0.95f, 0.95f, 0.95f, 1f);
    internal static readonly Color Cyan = new(0.35f, 0.85f, 1f, 1f);
    internal static readonly Color Yellow = new(1f, 0.85f, 0.15f, 1f);
    internal static readonly Color Grey = new(0.6f, 0.6f, 0.65f, 1f);
    // FFI's windows are the same gradient at 90 % brightness (measured on FFI's party screen 2026-12-10:
    // 40,40,158 vs 44,44,175 top, 1,1,104 vs 2,2,115 bottom)
    internal static readonly Color WindowTint = new(0.9f, 0.9f, 0.9f, 1f);
    // FFI's popups (its own UI_Common_WindowFrame03) are brighter: 65,65,199 top, 2,2,113 bottom = this gradient at ~97.5 %
    internal static readonly Color PopupTint = new(0.975f, 0.975f, 0.975f, 1f);
    internal static readonly Color BoxFill = new(0.10f, 0.12f, 0.40f, 0.85f);

    private static readonly Dictionary<string, Sprite> _sprites = new();
    private static Font _font;

    internal static Sprite S(string name) => _sprites.TryGetValue(name, out var s) ? s : null;

    // Call once when the menu opens (the title scene has the common UI sprites loaded).
    internal static void Init(Font font)
    {
        _font = font;
        if (_sprites.Count > 0) return;
        var want = new HashSet<string> { "UI_Common_WindowFrame01", "UI_Common_WindowFrame04", "UI_Common_Cursor01",
                                         "UI_Common_WhiteLine01", "UI_Common_Frame01", "UI_Common_Frame04",
                                         "UI_Common_kye_s", "UI_Common_kye_l",   // key-help icons (KeyBar)
                                         "UI_Common_Crossbutton01", "UI_Common_Circlebutton01", "UI_Common_Trianglebutton01",
                                         "UI_Common_Squarebutton01", "UI_Common_Abutton01", "UI_Common_Bbutton01",
                                         "UI_Common_Ybutton01", "UI_Common_Xbutton01" };
        foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>())
            if (s != null && want.Contains(s.name) && !_sprites.ContainsKey(s.name)) _sprites[s.name] = s;
        Plugin.L.LogInfo($"[MENUUI] sprites found: {string.Join(", ", _sprites.Keys)} (missing {want.Count - _sprites.Count})");
    }

    // The title's party screen calls Init; a session that starts from a save never opens it, so the prologue, the
    // epilogue and the Skip bar had no font (blank text). Then the font comes from the game's own loaded texts.
    private static void Ensure()
    {
        if (_font != null) return;
        var count = new Dictionary<string, (Font F, int N)>();
        foreach (var t in Resources.FindObjectsOfTypeAll<Text>())
        {
            var f = t != null ? t.font : null;
            if (f == null || f.name.StartsWith("Arial")) continue;
            count[f.name] = (f, count.TryGetValue(f.name, out var c) ? c.N + 1 : 1);
        }
        Font best = null; int n = 0;
        foreach (var (f, k) in count.Values) if (k > n) { best = f; n = k; }
        Plugin.L.LogInfo($"[MENUUI] no party screen this session: font {(best != null ? best.name : "Arial")} from the game's texts ({n})");
        Init(best != null ? best : Resources.GetBuiltinResource<Font>("Arial.ttf"));
    }

    // Overlay canvas with a black full-screen layer and a centred 1920x1080 root.
    internal static RectTransform Canvas(string name, out GameObject canvasGo)
    {
        Ensure();
        canvasGo = new GameObject(name);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var bg = Img(canvasGo.transform, "black", null, Color.black);
        bg.rectTransform.anchorMin = Vector2.zero;
        bg.rectTransform.anchorMax = Vector2.one;
        bg.rectTransform.offsetMin = Vector2.zero;
        bg.rectTransform.offsetMax = Vector2.zero;

        var root = new GameObject("root").AddComponent<RectTransform>();
        root.SetParent(canvasGo.transform, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(1920, 1080);
        return root;
    }

    internal static RectTransform Group(Transform parent, string name)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    internal static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    internal static Image Img(Transform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var im = go.AddComponent<Image>();
        im.sprite = sprite;
        im.color = color;
        im.raycastTarget = false;
        return im;
    }

    // FFI/FFV window: gradient fill + silver frame.
    internal static RectTransform Window(Transform parent, string name, float x, float y, float w, float h, bool popup = false)
    {
        var fill = Img(parent, name, S("UI_Common_WindowFrame04"), S("UI_Common_WindowFrame04") != null ? (popup ? PopupTint : WindowTint) : new Color(0.15f, 0.15f, 0.6f, 1f));
        Place(fill.rectTransform, x, y, w, h);
        var frameSprite = S("UI_Common_WindowFrame01");
        if (frameSprite != null)
        {
            var frame = Img(fill.transform, "frame", frameSprite, Color.white);
            frame.type = Image.Type.Sliced;
            frame.fillCenter = false;
            var rt = frame.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-6, -6);
            rt.offsetMax = new Vector2(6, 6);
        }
        return fill.rectTransform;
    }

    // Name/Class field as in FFI: UI_Common_Frame04 (see-through dark box with a light-blue outline; FFI's
    // party screen uses it, native 240x63). Falls back to a dark fill if the sprite is missing.
    internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
    {
        var f = S("UI_Common_Frame04");
        var fill = Img(parent, name, f, f != null ? Color.white : BoxFill);
        if (f != null) fill.type = Image.Type.Sliced;
        Place(fill.rectTransform, x, y, w, h);
        return fill.rectTransform;
    }

    internal static Image Line(Transform parent, float x, float y, float w)
    {
        var s = S("UI_Common_WhiteLine01");
        var im = Img(parent, "line", s, s != null ? Color.white : White);
        if (s != null) im.type = Image.Type.Sliced;
        Place(im.rectTransform, x, y, w, s != null ? 6 : 3);
        return im;
    }

    internal static Image Cursor(Transform parent)
    {
        var s = S("UI_Common_Cursor01");
        var im = Img(parent, "cursor", s, s != null ? Color.white : Yellow);
        Place(im.rectTransform, 0, 0, 80, 80);
        return im;
    }

    // Moves the hand so its tip sits just left of (x, yCentre).
    internal static void PointAt(Image cursor, float x, float yCentre)
    {
        Place(cursor.rectTransform, x - 84, yCentre - 40, 80, 80);
    }

    internal static Text Label(Transform parent, string text, float x, float y, float w, float h, int size,
        Color color, TextAnchor align = TextAnchor.MiddleLeft)
    {
        var go = new GameObject("text");
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.text = text;
        var sh = go.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
        sh.effectDistance = new Vector2(2, -2);
        Place(t.rectTransform, x, y, w, h);
        return t;
    }

    internal static Font GameFont(string titlePath)
    {
        try
        {
            var title = GameObject.Find(titlePath);
            var t = title?.transform.Find("screen_all_root/safe_root/copy_right_root/last_text");
            var txt = t?.GetComponent<Text>();
            if (txt != null && txt.font != null) return txt.font;
        }
        catch (Exception) { }
        Plugin.L.LogWarning("[MENUUI] game font not found; using Arial");
        return Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
