using System;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// [Title] TitleLogo = Swap: the title logo (title(Clone)/title_image) becomes ff1-cache/title_logo_en.png, its rect
// rescaled. When a *Title* scene loads, the logo is preloaded and looked for every frame in LateUpdate (before
// rendering) for up to 10 s, so FFV's is never drawn; after that twice a second, while the title is there.
public class TitleLogo : MonoBehaviour
{
    public TitleLogo(IntPtr ptr) : base(ptr) { }

    internal static bool On;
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
    private int _swappedId;

    // Called from Plugin.OnSceneLoaded.
    internal static void OnSceneLoaded(string sceneName)
    {
        if (!On) return;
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
        if (!On || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        if (!SceneManager.GetSceneByName("TitleScreen").isLoaded) return;   // the search is slow: not during play
        Poll("slow");
    }

    private void LateUpdate()
    {
        if (!On || Time.unscaledTime > _armUntil) return;
        Poll("fast");
    }

    private void Poll(string via)
    {
        var go = GameObject.Find("title_image");
        if (go == null) return;
        var img = go.GetComponent<Image>();
        if (img == null) return;
        int id = go.GetInstanceID();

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
}
