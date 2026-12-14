using System;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// Polls for the title logo Image (title(Clone)/title_image).
// Mode Log  : log its layout once, change nothing.
// Mode Swap : replace the sprite with ff1-cache/title_logo_en.png and rescale the rect.
// Fast=true : when a *Title* scene loads, preload the logo and poll every frame in
//             LateUpdate (before rendering) for up to 10 s, so the stock logo is never drawn.
public class TitleLogo : MonoBehaviour
{
    public TitleLogo(IntPtr ptr) : base(ptr) { }

    internal static string Mode = "Log";
    internal static bool Fast;
    private const string SpriteName = "ff1_title_logo";

    private static Texture2D _tex;
    private static Sprite _sprite;
    private static bool _loadFailed;
    private static float _armUntil;
    private static float _armedAt;
    private static int _armedFrame;

    private static Sprite _origSprite;
    private static Vector2 _origSize;
    private float _next;
    private int _loggedId;
    private int _swappedId;

    // Called from Plugin.OnSceneLoaded.
    internal static void OnSceneLoaded(string sceneName)
    {
        if (!Fast || Mode != "Swap") return;
        if (sceneName == null || sceneName.IndexOf("Title", StringComparison.OrdinalIgnoreCase) < 0) return;
        LoadCustom();
        _armedAt = Time.unscaledTime;
        _armedFrame = Time.frameCount;
        _armUntil = _armedAt + 10f;
        Plugin.L.LogInfo($"[LOGO] fast poll armed by scene {sceneName} (frame {_armedFrame}, t={Time.realtimeSinceStartup:F2})");
    }

    private void Update()
    {
        GameSwitchMenu.Tick();   // the title's Options "Game" row (title only)
        if (Mode == "Off") return;
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        Poll("slow");
    }

    private void LateUpdate()
    {
        if (!Fast || Mode != "Swap") return;
        if (Time.unscaledTime > _armUntil) return;
        Poll("fast");
    }

    private void Poll(string via)
    {
        var go = GameObject.Find("title_image");
        if (go == null) return;
        var img = go.GetComponent<Image>();
        if (img == null) return;
        int id = go.GetInstanceID();

        if (_loggedId != id)
        {
            _loggedId = id;
            Plugin.L.LogInfo($"[LOGO] first seen via {via}: frame {Time.frameCount} (armed frame {_armedFrame}, +{Time.frameCount - _armedFrame}), t={Time.realtimeSinceStartup:F2}, active={go.activeInHierarchy}, enabled={img.enabled}");
            LogLayout(go, img);
        }

        if (Mode != "Swap") return;

        // the logo follows the game (GameContext, switchable in the title's Options): FFV's own sprite back for FFV
        if (!GameContext.Ffi)
        {
            if (_swappedId == id && _origSprite != null)
            {
                img.sprite = _origSprite;
                img.rectTransform.sizeDelta = _origSize;
                Plugin.L.LogInfo("[LOGO] FFV's logo back (game FFV)");
            }
            _swappedId = 0;
            return;
        }

        if (_swappedId != id)
        {
            if (!LoadCustom()) return;
            var rt = img.rectTransform;
            var old = img.sprite;
            if (old != null && old.name != SpriteName) { _origSprite = old; _origSize = rt.sizeDelta; }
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
            _armUntil = 0f;
            Plugin.L.LogInfo($"[LOGO] swapped sprite via {via} at frame {Time.frameCount}, t={Time.realtimeSinceStartup:F2}");
        }
        else if (img.sprite == null || img.sprite.name != SpriteName)
        {
            img.sprite = _sprite;
            Plugin.L.LogInfo($"[LOGO] game replaced the sprite; re-applied via {via}");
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
