using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// Key-help row as on FFI's party screen: for each entry an icon, then its label, right-aligned.
// Icon = FFV's own sprites (the same ones FFI uses): keyboard keycaps UI_Common_kye_s (one-letter keys) /
// UI_Common_kye_l (named keys) with the key name printed on them; pad buttons UI_Common_<Cross|Circle|
// Triangle|Square>button01 (PlayStation) or UI_Common_<A|B|Y|X>button01 (Xbox). Plain text if a sprite is
// missing. Sizes measured on FFI's screen (2026-12-10), in 1920x1080 layout units.
internal sealed class KeyBar
{
    private const float Height = 58, SmallW = 58, LargeW = 124, PadW = 58, IconGap = 0, ItemGap = 40;
    private readonly RectTransform _root;
    private readonly float _w, _h;
    private string _sig = "";

    internal KeyBar(Transform parent, float x, float y, float w, float h)
    {
        _root = MenuUi.Group(parent, "keybar");
        MenuUi.Place(_root, x, y, w, h);
        _w = w;
        _h = h;
    }

    // Rebuilds only when the entries or the input device change.
    internal void Set(params (MenuKey Key, string Label)[] items)
    {
        string sig = (MenuInput.LastWasPad ? MenuInput.Pad.ToString() : "kb") + "|";
        foreach (var (k, l) in items) sig += k + ":" + l + ";";
        if (sig == _sig) return;
        _sig = sig;
        for (int i = _root.childCount - 1; i >= 0; i--) Object.Destroy(_root.GetChild(i).gameObject);

        // lay out from the right edge
        float x = _w;
        for (int i = items.Length - 1; i >= 0; i--)
        {
            var (key, label) = items[i];
            var text = MenuUi.Label(_root, label, 0, 0, 10, _h, 30, MenuUi.White);
            float tw = text.preferredWidth;
            x -= tw;
            MenuUi.Place(text.rectTransform, x, 0, tw + 4, _h);
            x -= IconGap;
            x -= Icon(key, x);
            x -= ItemGap;
        }
    }

    // Draws the icon ending at `right`; returns its width.
    private float Icon(MenuKey key, float right)
    {
        string name = MenuInput.Label(key);
        float y = (_h - Height) / 2f;
        if (MenuInput.LastWasPad && MenuInput.Pad != MenuInput.Layout.None)
        {
            var pad = MenuUi.S($"UI_Common_{name}button01");
            if (pad != null)
            {
                var im = MenuUi.Img(_root, "pad", pad, Color.white);
                im.preserveAspect = true;
                MenuUi.Place(im.rectTransform, right - PadW, y, PadW, Height);
                return PadW;
            }
        }
        else
        {
            bool small = name.Length == 1;
            var cap = MenuUi.S(small ? "UI_Common_kye_s" : "UI_Common_kye_l");
            if (cap != null)
            {
                float w = small ? SmallW : LargeW;
                var im = MenuUi.Img(_root, "key", cap, Color.white);
                MenuUi.Place(im.rectTransform, right - w, y, w, Height);
                var t = MenuUi.Label(im.transform, name, 0, 0, w, Height, small ? 22 : 20, new Color(0.15f, 0.15f, 0.15f, 1f), TextAnchor.MiddleCenter);
                Object.Destroy(t.GetComponent<Shadow>());
                t.fontStyle = FontStyle.Bold;
                return w;
            }
        }
        // fallback: the key name as text
        var f = MenuUi.Label(_root, name, 0, 0, 10, _h, 30, MenuUi.White);
        float fw = f.preferredWidth;
        MenuUi.Place(f.rectTransform, right - fw, 0, fw + 4, _h);
        return fw;
    }
}
