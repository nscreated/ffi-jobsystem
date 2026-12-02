using System;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// Polls for the title logo Image (title(Clone)/title_image).
// Mode Log  : log its layout once, change nothing.
// Mode Swap : replace the sprite with ff1-cache/title_logo_en.png and rescale the rect.
public class TitleLogo : MonoBehaviour
{
    public TitleLogo(IntPtr ptr) : base(ptr) { }

    internal static string Mode = "Log";
    private const string SpriteName = "ff1_title_logo";

    private static Texture2D _tex;
    private static Sprite _sprite;
    private static bool _loadFailed;

    private float _next;
    private int _loggedId;
    private int _swappedId;

    private void Update()
    {
        if (Mode == "Off") return;
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;

        var go = GameObject.Find("title_image");
        if (go == null) return;
        var img = go.GetComponent<Image>();
        if (img == null) return;
        int id = go.GetInstanceID();

        if (_loggedId != id)
        {
            _loggedId = id;
            LogLayout(go, img);
        }

        if (Mode != "Swap") return;

        if (_swappedId != id)
        {
            if (!LoadCustom()) return;
            var rt = img.rectTransform;
            var old = img.sprite;
            if (rt.anchorMin == rt.anchorMax && old != null && old.rect.width > 0f)
            {
                float scale = rt.rect.width / old.rect.width;
                rt.sizeDelta = new Vector2(_sprite.rect.width * scale, _sprite.rect.height * scale);
                Plugin.L.LogInfo($"[LOGO] scale {scale:F3}, new sizeDelta {rt.sizeDelta}");
            }
            else
            {
                Plugin.L.LogWarning("[LOGO] rect is stretch-anchored or old sprite missing; sprite swapped, size untouched");
            }
            img.sprite = _sprite;
            _swappedId = id;
            Plugin.L.LogInfo("[LOGO] swapped sprite");
        }
        else if (img.sprite == null || img.sprite.name != SpriteName)
        {
            img.sprite = _sprite;
            Plugin.L.LogInfo("[LOGO] game replaced the sprite; re-applied");
        }
    }

    private static bool LoadCustom()
    {
        if (_sprite != null) return true;
        if (_loadFailed) return false;
        try
        {
            var path = Path.Combine(Paths.BepInExRootPath, "ff1-cache", "title_logo_en.png");
            if (!File.Exists(path))
            {
                Plugin.L.LogWarning($"[LOGO] missing {path}");
                _loadFailed = true;
                return false;
            }
            var bytes = File.ReadAllBytes(path);
            _tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(_tex, bytes))
            {
                Plugin.L.LogWarning("[LOGO] LoadImage failed");
                _loadFailed = true;
                return false;
            }
            _tex.name = SpriteName;
            _tex.hideFlags = HideFlags.HideAndDontSave;
            _sprite = Sprite.Create(_tex, new Rect(0, 0, _tex.width, _tex.height),
                new Vector2(0.5f, 0.5f), 100f);
            _sprite.name = SpriteName;
            _sprite.hideFlags = HideFlags.HideAndDontSave;
            Plugin.L.LogInfo($"[LOGO] loaded {_tex.width}x{_tex.height} from {path}");
            return true;
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[LOGO] load error: {e}");
            _loadFailed = true;
            return false;
        }
    }

    private static void LogLayout(GameObject go, Image img)
    {
        try
        {
            var rt = img.rectTransform;
            var sp = img.sprite;
            string path = go.name;
            for (var t = go.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
            Plugin.L.LogInfo($"[LOGO] path: {path}");
            Plugin.L.LogInfo($"[LOGO] sprite: {(sp != null ? sp.name : "null")} rect {(sp != null ? sp.rect.ToString() : "-")} ppu {(sp != null ? sp.pixelsPerUnit : 0f)}");
            Plugin.L.LogInfo($"[LOGO] image type {img.type}, preserveAspect {img.preserveAspect}, color {img.color}");
            Plugin.L.LogInfo($"[LOGO] anchors {rt.anchorMin}..{rt.anchorMax}, pivot {rt.pivot}, sizeDelta {rt.sizeDelta}, rect {rt.rect}, pos {rt.anchoredPosition}");
            var parent = go.transform.parent;
            if (parent != null)
                for (int i = 0; i < parent.childCount; i++)
                    Plugin.L.LogInfo($"[LOGO] sibling: {parent.GetChild(i).name}");
        }
        catch (Exception e)
        {
            Plugin.L.LogError($"[LOGO] layout log error: {e}");
        }
    }
}
